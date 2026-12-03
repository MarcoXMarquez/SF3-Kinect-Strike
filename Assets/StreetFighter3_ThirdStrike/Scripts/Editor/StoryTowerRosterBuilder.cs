using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Constructor automatizado de todos los luchadores y escenarios de la Torre MK3 del Modo Historia:
/// Piso 1: Ken (Japón) | Piso 2: Chun-Li (China) | Piso 3: Alex (Nueva York)
/// Piso 4: Ibuki (Aldea Ninja) | Piso 5: Urien (Tumba Olímpica) | Piso 6: Akuma (Santuario Luna Roja).
/// </summary>
[InitializeOnLoad]
public static class StoryTowerRosterBuilder
{
    private const string RosterAssetPath = "Assets/StreetFighter3_ThirdStrike/Resources/JapanDuelRoster.asset";
    private const string MaterialPath = "Assets/StreetFighter3_ThirdStrike/Materials/Stage_ChromaKey.mat";
    private const string ShaderPath = "Assets/StreetFighter3_ThirdStrike/Shaders/SF3ChromaKeySprite.shader";
    private const string SessionKey = "KINECT_STRIKE_FULL_MK3_TOWER_V2";

    private static readonly (string motionName, string[] candidateSubFolders)[] StandardMotions =
    {
        ("light_punch",        new[] { "02_Normals/light_punch" }),
        ("heavy_punch",        new[] { "02_Normals/heavy_punch" }),
        ("light_kick",         new[] { "02_Normals/light_kick" }),
        ("heavy_kick",         new[] { "02_Normals/heavy_kick" }),
        ("crouch_light_punch", new[] { "02_Normals/crouch_light_punch" }),
        ("crouch_heavy_punch", new[] { "02_Normals/crouch_heavy_punch" }),
        ("crouch_light_kick",  new[] { "02_Normals/crouch_light_kick" }),
        ("crouch_heavy_kick",  new[] { "02_Normals/crouch_heavy_kick" }),
        ("jump_light_punch",   new[] { "02_Normals/jump_light_punch" }),
        ("jump_heavy_punch",   new[] { "02_Normals/jump_heavy_punch" }),
        ("jump_light_kick",    new[] { "02_Normals/jump_light_kick" }),
        ("jump_heavy_kick",    new[] { "02_Normals/jump_heavy_kick" }),
        ("idle_stance",        new[] { "01_Movement/idle_stance" }),
        ("walk_forward",       new[] { "01_Movement/walk_forward" }),
        ("walk_backward",      new[] { "01_Movement/walk_backward" }),
        ("jump_neutral",       new[] { "01_Movement/jump_neutral" }),
        ("crouch_idle",        new[] { "01_Movement/crouch_idle" }),
        ("victory_pose_1",     new[] { "06_Intros_Victories/victory_pose_1", "06_Intros_Victories/victory_pose_2", "06_Intros_Victories/win" }),
        ("block_standing",     new[] { "04_Defense_Hit/block_standing" }),
        ("hit_standing",       new[] { "04_Defense_Hit/hit_standing" }),
        ("defeat_timeout",     new[] { "07_Secondary_Extras/defeat_timeout", "04_Defense_Hit/hit_standing" }),
    };

    private struct StageLayerSpec
    {
        public string name;
        public string spritePath;
        public string sortingLayer;
        public int sortingOrder;
        public Vector3 position;
        public Vector3 scale;
        public bool useChromaKey;
        public float parallaxX;
        public float parallaxY;
    }

    static StoryTowerRosterBuilder()
    {
        EditorApplication.delayCall += AutoEnsureFullTowerReady;
    }

    private static void AutoEnsureFullTowerReady()
    {
        if (Application.isPlaying || EditorApplication.isCompiling || EditorApplication.isUpdating)
        {
            return;
        }

        if (SessionState.GetBool(SessionKey, false))
        {
            return;
        }

        DuelRoster roster = AssetDatabase.LoadAssetAtPath<DuelRoster>(RosterAssetPath);
        string[] requiredIds = { "ChunLi", "Alex", "Ibuki", "Urien", "Akuma" };
        bool rosterReady = roster != null && roster.extraFighters != null &&
            requiredIds.All(id => roster.extraFighters.Any(f =>
                f != null && string.Equals(f.id, id, StringComparison.OrdinalIgnoreCase) &&
                f.motions != null && f.motions.Length >= 15));

        string[] requiredScenes =
        {
            "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_China.unity",
            "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_USA.unity",
            "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_Ibuki.unity",
            "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_Tomb.unity",
            "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_Akuma.unity",
        };
        bool scenesReady = requiredScenes.All(p => File.Exists(p) && File.ReadAllText(p).Contains("defaultOpponentId"));

        SessionState.SetBool(SessionKey, true);
        if (!rosterReady || !scenesReady)
        {
            BuildFullStoryTower();
        }
    }

    [MenuItem("Kinet Strike Tools/Build Full MK3 Story Tower (All 6 Stages & Fighters)")]
    [MenuItem("SF3 Tools/Build Full MK3 Story Tower (All 6 Stages & Fighters)")]
    public static void BuildFullStoryTower()
    {
        // 1. Hornear los 5 rivales extra en JapanDuelRoster.asset (Ken y Ryu ya existen)
        UpsertFighterInRoster("ChunLi", "CHUN-LI", "ChunLi_", "Assets/StreetFighter3_ThirdStrike/Characters/16_Chun_Li", 11, 3);
        UpsertFighterInRoster("Alex",   "ALEX",    "Alex_",   "Assets/StreetFighter3_ThirdStrike/Characters/01_Alex",    17, 3);
        UpsertFighterInRoster("Ibuki",  "IBUKI",   "Ibuki_",  "Assets/StreetFighter3_ThirdStrike/Characters/07_Ibuki",   22, 5);
        UpsertFighterInRoster("Urien",  "URIEN",   "Urien_",  "Assets/StreetFighter3_ThirdStrike/Characters/13_Urien",    6, 2);
        UpsertFighterInRoster("Akuma",  "AKUMA",   "Akuma_",  "Assets/StreetFighter3_ThirdStrike/Characters/14_Akuma_Gouki", 10, 2);

        // 2. Piso 2: China (Chun-Li) con props animados
        SF3ChinaStageBuilder.BuildChinaStage();

        // 3. Piso 3: Nueva York — Calles de EE.UU. (Alex)
        BuildCustomTowerStage(
            stageRootName: "Stage_USA",
            prefabPath: "Assets/StreetFighter3_ThirdStrike/Prefabs/Stage_USA.prefab",
            scenePath: "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_USA.unity",
            opponentId: "Alex",
            bgmResource: "Audio/BGM_USA",
            layers: new[]
            {
                new StageLayerSpec
                {
                    name = "NYC_Skyline",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/USA_Ken_Alex/alex-bg.png",
                    sortingLayer = "Background_Distant",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.65f, 0f),
                    scale = new Vector3(1.08f, 1.08f, 1f),
                    useChromaKey = false,
                    parallaxX = 0.25f,
                    parallaxY = 0.03f
                },
                new StageLayerSpec
                {
                    name = "NYC_Street_Bridge",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/USA_Ken_Alex/alex01.png",
                    sortingLayer = "Floor_Ground",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.58f, 0f),
                    scale = new Vector3(1.02f, 1.02f, 1f),
                    useChromaKey = true,
                    parallaxX = 1.00f,
                    parallaxY = 0f
                }
            }
        );

        // 4. Piso 4: Aldea Ninja al Atardecer — Japón (Ibuki)
        BuildCustomTowerStage(
            stageRootName: "Stage_Ibuki",
            prefabPath: "Assets/StreetFighter3_ThirdStrike/Prefabs/Stage_Ibuki.prefab",
            scenePath: "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_Ibuki.unity",
            opponentId: "Ibuki",
            bgmResource: "Audio/BGM_Ibuki",
            layers: new[]
            {
                new StageLayerSpec
                {
                    name = "Twilight_Sky",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/Japan_Ibuki/ibuki-bg-layer2.png",
                    sortingLayer = "Background_Distant",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.65f, 0f),
                    scale = new Vector3(1.32f, 1.32f, 1f),
                    useChromaKey = false,
                    parallaxX = 0.20f,
                    parallaxY = 0.03f
                },
                new StageLayerSpec
                {
                    name = "Ninja_Village_Mid",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/Japan_Ibuki/ibuki03.png",
                    sortingLayer = "Midground_Temple",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.62f, 0f),
                    scale = new Vector3(1.12f, 1.12f, 1f),
                    useChromaKey = true,
                    parallaxX = 0.48f,
                    parallaxY = 0.04f
                },
                new StageLayerSpec
                {
                    name = "Village_Street_Floor",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/Japan_Ibuki/ibuki-bg-layer1.png",
                    sortingLayer = "Floor_Ground",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.58f, 0f),
                    scale = new Vector3(1.05f, 1.05f, 1f),
                    useChromaKey = true,
                    parallaxX = 1.00f,
                    parallaxY = 0f
                }
            }
        );

        // 5. Piso 5: Tumba Olímpica — Grecia (Urien)
        BuildCustomTowerStage(
            stageRootName: "Stage_Tomb",
            prefabPath: "Assets/StreetFighter3_ThirdStrike/Prefabs/Stage_Tomb.prefab",
            scenePath: "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_Tomb.unity",
            opponentId: "Urien",
            bgmResource: "Audio/BGM_Tomb",
            layers: new[]
            {
                new StageLayerSpec
                {
                    name = "Olympian_Cavern_Back",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/Tomb_Urien/urien-bg-layer2.png",
                    sortingLayer = "Background_Distant",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.65f, 0f),
                    scale = new Vector3(1.28f, 1.28f, 1f),
                    useChromaKey = false,
                    parallaxX = 0.25f,
                    parallaxY = 0.03f
                },
                new StageLayerSpec
                {
                    name = "Olympian_Columns_Floor",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/Tomb_Urien/urien-bg-layer1.png",
                    sortingLayer = "Floor_Ground",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.58f, 0f),
                    scale = new Vector3(1.02f, 1.02f, 1f),
                    useChromaKey = true,
                    parallaxX = 1.00f,
                    parallaxY = 0f
                }
            }
        );

        // 6. Piso 6 (JEFE FINAL): Santuario de la Luna Roja (Akuma / Gouki)
        BuildCustomTowerStage(
            stageRootName: "Stage_Akuma",
            prefabPath: "Assets/StreetFighter3_ThirdStrike/Prefabs/Stage_Akuma.prefab",
            scenePath: "Assets/StreetFighter3_ThirdStrike/Scenes/Sandbox_Akuma.unity",
            opponentId: "Akuma",
            bgmResource: "Audio/BGM_Akuma",
            layers: new[]
            {
                new StageLayerSpec
                {
                    name = "Killing_Moon_Sky",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/General_Stages/akuma-bg-layer1.png",
                    sortingLayer = "Background_Distant",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.65f, 0f),
                    scale = new Vector3(1.25f, 1.25f, 1f),
                    useChromaKey = false,
                    parallaxX = 0.20f,
                    parallaxY = 0.02f
                },
                new StageLayerSpec
                {
                    name = "Akuma_Shrine_Floor",
                    spritePath = "Assets/StreetFighter3_ThirdStrike/Stages/General_Stages/akuma-bg-layer2.png",
                    sortingLayer = "Floor_Ground",
                    sortingOrder = 0,
                    position = new Vector3(0f, 1.58f, 0f),
                    scale = new Vector3(1.05f, 1.05f, 1f),
                    useChromaKey = true,
                    parallaxX = 1.00f,
                    parallaxY = 0f
                }
            }
        );

        Debug.Log("🏯 [KINECT STRIKE] Torre MK3 completa generada: 6 luchadores (Ken, Chun-Li, Alex, Ibuki, Urien, Akuma) y 6 escenarios jugables registrados en Build Settings.");
    }

    private static void BuildCustomTowerStage(
        string stageRootName,
        string prefabPath,
        string scenePath,
        string opponentId,
        string bgmResource,
        StageLayerSpec[] layers)
    {
        Material chromaMat = GetOrCreateChromaKeyMaterial();

        foreach (StageLayerSpec spec in layers)
        {
            ConfigureStageSpriteImport(spec.spritePath);
        }

        GameObject stageRoot = new GameObject(stageRootName);
        try
        {
            List<ParallaxBackground.ParallaxLayer> parallaxLayers = new List<ParallaxBackground.ParallaxLayer>();

            foreach (StageLayerSpec spec in layers)
            {
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(spec.spritePath);
                if (sp == null)
                {
                    Debug.LogWarning($"[StoryTowerRosterBuilder] Sprite no encontrado: {spec.spritePath}");
                    continue;
                }

                GameObject layerObj = new GameObject(spec.name);
                layerObj.transform.SetParent(stageRoot.transform, false);
                layerObj.transform.localPosition = spec.position;
                layerObj.transform.localScale = spec.scale;

                SpriteRenderer sr = layerObj.AddComponent<SpriteRenderer>();
                sr.sprite = sp;
                sr.sortingLayerName = spec.sortingLayer;
                sr.sortingOrder = spec.sortingOrder;
                if (spec.useChromaKey && chromaMat != null)
                {
                    sr.sharedMaterial = chromaMat;
                }

                parallaxLayers.Add(new ParallaxBackground.ParallaxLayer
                {
                    layerTransform = layerObj.transform,
                    parallaxFactorX = spec.parallaxX,
                    parallaxFactorY = spec.parallaxY
                });
            }

            // Colisionador físico de suelo (superficie alineada automáticamente a FloorY por JapanDuel)
            GameObject ground = new GameObject("Ground_Collider");
            ground.transform.SetParent(stageRoot.transform, false);
            ground.transform.localPosition = new Vector3(0f, -0.1f, 0f);
            BoxCollider2D floorCol = ground.AddComponent<BoxCollider2D>();
            floorCol.size = new Vector2(14f, 0.2f);

            // Paredes invisibles laterales
            GameObject leftWall = new GameObject("Wall_Left");
            leftWall.transform.SetParent(stageRoot.transform, false);
            leftWall.transform.localPosition = new Vector3(-6.5f, 2f, 0f);
            leftWall.AddComponent<BoxCollider2D>().size = new Vector2(0.5f, 6f);

            GameObject rightWall = new GameObject("Wall_Right");
            rightWall.transform.SetParent(stageRoot.transform, false);
            rightWall.transform.localPosition = new Vector3(6.5f, 2f, 0f);
            rightWall.AddComponent<BoxCollider2D>().size = new Vector2(0.5f, 6f);

            ParallaxBackground parallax = stageRoot.AddComponent<ParallaxBackground>();
            parallax.layers = parallaxLayers.ToArray();

            string prefabDir = Path.GetDirectoryName(prefabPath);
            if (!string.IsNullOrEmpty(prefabDir) && !Directory.Exists(prefabDir))
            {
                Directory.CreateDirectory(prefabDir);
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(stageRoot, prefabPath);
            SetupCombatScene(scenePath, prefab, opponentId, bgmResource);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(stageRoot);
        }
    }

    private static void SetupCombatScene(string scenePath, GameObject stagePrefab, string opponentId, string bgmResource)
    {
        Scene targetScene;
        bool alreadyLoaded = false;
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene s = SceneManager.GetSceneAt(i);
            if (s.path == scenePath)
            {
                alreadyLoaded = true;
                break;
            }
        }

        if (alreadyLoaded)
        {
            targetScene = SceneManager.GetSceneByPath(scenePath);
        }
        else if (File.Exists(scenePath))
        {
            targetScene = EditorSceneManager.OpenScene(scenePath, OpenSceneMode.Additive);
        }
        else
        {
            targetScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        }

        foreach (GameObject root in targetScene.GetRootGameObjects())
        {
            UnityEngine.Object.DestroyImmediate(root);
        }

        GameObject camObj = new GameObject("Main Camera");
        camObj.tag = "MainCamera";
        SceneManager.MoveGameObjectToScene(camObj, targetScene);
        Camera cam = camObj.AddComponent<Camera>();
        cam.orthographic = true;
        cam.orthographicSize = 2.3f;
        cam.backgroundColor = new Color(0.03f, 0.03f, 0.05f, 1f);
        camObj.transform.position = new Vector3(0f, 1.65f, -10f);
        camObj.AddComponent<AudioListener>();
        camObj.AddComponent<StageParallaxTester>();

        JapanDuel duel = camObj.AddComponent<JapanDuel>();
        SerializedObject soDuel = new SerializedObject(duel);
        SerializedProperty oppProp = soDuel.FindProperty("defaultOpponentId");
        SerializedProperty bgmProp = soDuel.FindProperty("defaultBgmResource");
        if (oppProp != null) oppProp.stringValue = opponentId;
        if (bgmProp != null) bgmProp.stringValue = bgmResource;
        soDuel.ApplyModifiedPropertiesWithoutUndo();

        GameObject stageInstance = PrefabUtility.InstantiatePrefab(stagePrefab, targetScene) as GameObject;
        if (stageInstance != null)
        {
            stageInstance.transform.position = Vector3.zero;
        }

        EditorSceneManager.SaveScene(targetScene, scenePath);
        if (!alreadyLoaded && SceneManager.sceneCount > 1)
        {
            EditorSceneManager.CloseScene(targetScene, true);
        }

        // Registrar en EditorBuildSettings si falta
        List<EditorBuildSettingsScene> scenes = EditorBuildSettings.scenes.ToList();
        if (!scenes.Any(s => string.Equals(s.path, scenePath, StringComparison.OrdinalIgnoreCase)))
        {
            scenes.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }

    private static void ConfigureStageSpriteImport(string path)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null) return;

        bool changed = importer.textureType != TextureImporterType.Sprite
            || importer.spriteImportMode != SpriteImportMode.Single
            || Mathf.Abs(importer.spritePixelsPerUnit - 100f) > 0.01f
            || importer.filterMode != FilterMode.Point
            || importer.mipmapEnabled
            || importer.textureCompression != TextureImporterCompression.Uncompressed;

        if (!changed) return;

        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.filterMode = FilterMode.Point;
        importer.mipmapEnabled = false;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.alphaIsTransparency = true;
        importer.SaveAndReimport();
    }

    private static Material GetOrCreateChromaKeyMaterial()
    {
        Material mat = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (mat != null) return mat;

        Shader shader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath) ?? Shader.Find("SF3/ChromaKeySprite");
        if (shader == null) return null;

        mat = new Material(shader);
        mat.SetFloat("_Cutoff", 0.22f);
        AssetDatabase.CreateAsset(mat, MaterialPath);
        AssetDatabase.SaveAssets();
        return mat;
    }

    public static void UpsertFighterInRoster(
        string fighterId,
        string displayName,
        string voicePrefix,
        string characterFolder,
        int crouchTrimMaxFrames = 0,
        int crouchLoopStartFrame = 2)
    {
        DuelRoster roster = AssetDatabase.LoadAssetAtPath<DuelRoster>(RosterAssetPath);
        if (roster == null)
        {
            Debug.LogError($"[StoryTowerRosterBuilder] No se encontró {RosterAssetPath}");
            return;
        }

        List<DuelRoster.Motion> builtMotions = new List<DuelRoster.Motion>();
        foreach (var (motionName, candidateSubFolders) in StandardMotions)
        {
            Sprite[] sprites = Array.Empty<Sprite>();
            foreach (string subFolder in candidateSubFolders)
            {
                string fullDir = Path.Combine(characterFolder, subFolder).Replace("\\", "/");
                sprites = LoadSortedSpritesFromFolder(fullDir);
                if (sprites.Length > 0) break;
            }

            if (sprites.Length == 0)
            {
                Debug.LogWarning($"[StoryTowerRosterBuilder] {fighterId}: sin sprites para {motionName}");
                continue;
            }

            int loopStart = 0;
            if (motionName == "crouch_idle" && crouchTrimMaxFrames > 0 && sprites.Length > crouchTrimMaxFrames)
            {
                sprites = sprites.Take(crouchTrimMaxFrames).ToArray();
                loopStart = Mathf.Clamp(crouchLoopStartFrame, 0, Mathf.Max(0, sprites.Length - 1));
            }

            builtMotions.Add(new DuelRoster.Motion
            {
                name = motionName,
                frames = sprites,
                loopStartFrame = loopStart
            });
        }

        List<DuelRoster.FighterProfile> list = roster.extraFighters != null
            ? new List<DuelRoster.FighterProfile>(roster.extraFighters)
            : new List<DuelRoster.FighterProfile>();

        int existingIdx = list.FindIndex(f => f != null && string.Equals(f.id, fighterId, StringComparison.OrdinalIgnoreCase));
        DuelRoster.FighterProfile profile = new DuelRoster.FighterProfile
        {
            id = fighterId,
            displayName = displayName,
            voicePrefix = voicePrefix,
            motions = builtMotions.ToArray()
        };

        if (existingIdx >= 0) list[existingIdx] = profile;
        else list.Add(profile);

        roster.extraFighters = list.ToArray();
        EditorUtility.SetDirty(roster);
        AssetDatabase.SaveAssets();
        Debug.Log($"[StoryTowerRosterBuilder] {displayName} registrado en JapanDuelRoster ({builtMotions.Count} animaciones).");
    }

    private static Sprite[] LoadSortedSpritesFromFolder(string assetFolder)
    {
        if (!Directory.Exists(assetFolder)) return Array.Empty<Sprite>();

        string[] pngFiles = Directory.GetFiles(assetFolder, "*.png", SearchOption.TopDirectoryOnly)
            .OrderBy(f =>
            {
                string stem = Path.GetFileNameWithoutExtension(f);
                return int.TryParse(stem, out int n) ? n : int.MaxValue;
            })
            .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        List<Sprite> sprites = new List<Sprite>(pngFiles.Length);
        foreach (string file in pngFiles)
        {
            string unityPath = file.Replace("\\", "/");
            Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(unityPath);
            if (sp != null) sprites.Add(sp);
        }
        return sprites.ToArray();
    }
}
