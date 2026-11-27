#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using StreetFighter3.AI.Steering;
using StreetFighter3.Environment;

namespace StreetFighter3.EditorTools
{
    /// <summary>
    /// Generador automático de la escena "FlockingMinigame.unity" (Tormenta de Fuego / Parry Swarm).
    /// Arena táctica amplia (orthographicSize = 6.4) con:
    /// - Escenario completo del Templo Suzaku (cielo + templo + tejado, ocultables con F8 en Espejo AR)
    /// - Diseño arquitectónico variado: muros en L, pasillos laterales y columnas escoltando el altar central
    /// - Personaje Ryu y enjambre de 32 llamas proporcionados para lectura táctica fluida
    /// - Portal Dimensional Rinnegan en el altar central.
    /// </summary>
    public static class FlockingMinigameBuilder
    {
        private const string RYU_IDLE_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/02_Ryu/01_Movement/idle_stance";
        private const string RYU_WALK_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/02_Ryu/01_Movement/walk_forward";
        private const string SWARM_FLAME_PATH = "Assets/StreetFighter3_ThirdStrike/Effects/03_Flame_Burst_Impact";
        private const string PARRY_FLASH_PATH = "Assets/StreetFighter3_ThirdStrike/Effects/05_Parry_Blue_Flash_Iconic";
        private const string ENERGY_ORB_PATH = "Assets/StreetFighter3_ThirdStrike/Effects/09_Guard_Block_Sparks";
        private const string SUPER_BURST_PATH = "Assets/StreetFighter3_ThirdStrike/Effects/15_Super_Art_Flash_Burst";
        private const string CRIT_SPARKS_PATH = "Assets/StreetFighter3_ThirdStrike/Effects/20_Critical_Hit_Sparks_Red";

        private const string STAGE_SKY_PATH = "Assets/StreetFighter3_ThirdStrike/Stages/Japan_Ryu/ryu-sky.png";
        private const string STAGE_TEMPLE_PATH = "Assets/StreetFighter3_ThirdStrike/Stages/Japan_Ryu/ryu-temple.png";
        private const string STAGE_ROOF_PATH = "Assets/StreetFighter3_ThirdStrike/Stages/Japan_Ryu/ryu-roof.png";

        private const string STONE_MATERIAL_PATH = "Assets/StreetFighter3_ThirdStrike/Materials/StonePillar_Material.mat";
        private const string PORTAL_MATERIAL_PATH = "Assets/StreetFighter3_ThirdStrike/Materials/RinneganPortal_Material.mat";

        private const string SCENE_PATH = "Assets/StreetFighter3_ThirdStrike/Scenes/FlockingMinigame.unity";
        private const string BORDER_MAT_PATH = "Assets/StreetFighter3_ThirdStrike/Materials/FlockingArenaBorder_Material.mat";
        private const string ACCENT_MAT_PATH = "Assets/StreetFighter3_ThirdStrike/Materials/FlockingWallTrim_Material.mat";

        [MenuItem("Tools/Flocking/Generar Escena Minijuego Flocking (Parry Swarm)")]
        public static void BuildFlockingMinigameScene()
        {
            Debug.Log("[FlockingMinigameBuilder] Construyendo arena táctica amplia de FlockingMinigame...");

            Sprite[] ryuIdle = LoadSortedSprites(RYU_IDLE_PATH);
            Sprite[] ryuWalk = LoadSortedSprites(RYU_WALK_PATH);
            Sprite[] swarmFlames = LoadSortedSprites(SWARM_FLAME_PATH);
            Sprite[] parryFlash = LoadSortedSprites(PARRY_FLASH_PATH);
            Sprite[] energyOrbs = LoadSortedSprites(ENERGY_ORB_PATH);
            Sprite[] superBurst = LoadSortedSprites(SUPER_BURST_PATH);
            Sprite[] critSparks = LoadSortedSprites(CRIT_SPARKS_PATH);

            Material stoneMaterial = AssetDatabase.LoadAssetAtPath<Material>(STONE_MATERIAL_PATH);
            Material portalMaterial = AssetDatabase.LoadAssetAtPath<Material>(PORTAL_MATERIAL_PATH);
            Material borderMaterial = GetOrCreateUnlitMaterial(BORDER_MAT_PATH, new Color(1f, 0.80f, 0.22f, 0.92f));
            Material trimMaterial = GetOrCreateUnlitMaterial(ACCENT_MAT_PATH, new Color(0.22f, 0.85f, 1f, 0.78f));

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            GameObject root = new GameObject("MinijuegoFlocking_Root");

            // 1. Cámara ortográfica amplia para dar sensación táctica y espacio al enjambre
            GameObject camObj = new GameObject("MainCamera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(root.transform, false);
            camObj.transform.localPosition = new Vector3(0f, 0f, -10f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 6.4f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.03f, 0.04f, 0.08f, 1f);
            camObj.AddComponent<AudioListener>();

            // 2. Fondo completo de Suzaku Castle (cielo + templo + tejado) sin obstrucciones
            GameObject envRoot = new GameObject("Environment");
            envRoot.transform.SetParent(root.transform, false);

            List<Renderer> arBackgroundRenderers = new List<Renderer>();

            SpriteRenderer skyRenderer = CreateFittedBackdropLayer(
                envRoot.transform,
                "Stage_Suzaku_Sky",
                STAGE_SKY_PATH,
                new Vector3(0f, 0.5f, 5f),
                24.5f,
                14.0f,
                new Color(0.66f, 0.70f, 0.90f, 1f),
                -40);
            if (skyRenderer != null) arBackgroundRenderers.Add(skyRenderer);

            SpriteRenderer templeRenderer = CreateFittedBackdropLayer(
                envRoot.transform,
                "Stage_Suzaku_Temple",
                STAGE_TEMPLE_PATH,
                new Vector3(0f, 0.2f, 4f),
                23.5f,
                13.2f,
                new Color(0.56f, 0.58f, 0.72f, 1f),
                -30);
            if (templeRenderer != null) arBackgroundRenderers.Add(templeRenderer);

            SpriteRenderer roofRenderer = CreateFittedBackdropLayer(
                envRoot.transform,
                "Stage_Suzaku_Roof",
                STAGE_ROOF_PATH,
                new Vector3(0f, -4.1f, 3.5f),
                24.0f,
                5.4f,
                new Color(0.54f, 0.56f, 0.70f, 1f),
                -25);
            if (roofRenderer != null) arBackgroundRenderers.Add(roofRenderer);

            // Marco dorado de la arena amplia (-9.3..9.3 en X, -4.75..4.45 en Y)
            CreateSolidQuad(envRoot.transform, "Border_Top", new Vector3(0f, 4.55f, 1f), new Vector3(18.9f, 0.11f, 1f), borderMaterial);
            CreateSolidQuad(envRoot.transform, "Border_Bottom", new Vector3(0f, -4.85f, 1f), new Vector3(18.9f, 0.11f, 1f), borderMaterial);
            CreateSolidQuad(envRoot.transform, "Border_Left", new Vector3(-9.45f, -0.15f, 1f), new Vector3(0.11f, 9.51f, 1f), borderMaterial);
            CreateSolidQuad(envRoot.transform, "Border_Right", new Vector3(9.45f, -0.15f, 1f), new Vector3(0.11f, 9.51f, 1f), borderMaterial);

            // 3. Arquitectura táctica variada (muros en L, pasillos y santuario central con bordes luminosos)
            GameObject wallsRoot = new GameObject("TempleObstacles");
            wallsRoot.transform.SetParent(envRoot.transform, false);

            Material wallMat = stoneMaterial != null ? stoneMaterial : borderMaterial;
            List<Rect> obstacleRects = new List<Rect>();

            // Muro en L superior-izquierdo
            AddDetailedWall(wallsRoot.transform, "Wall_NW_Horiz", new Vector2(-5.4f, 2.35f), new Vector2(3.6f, 0.62f), wallMat, trimMaterial, obstacleRects);
            AddDetailedWall(wallsRoot.transform, "Wall_NW_Vert", new Vector2(-6.9f, 1.05f), new Vector2(0.62f, 2.1f), wallMat, trimMaterial, obstacleRects);

            // Muro en L inferior-derecho (espejado)
            AddDetailedWall(wallsRoot.transform, "Wall_SE_Horiz", new Vector2(5.4f, -2.55f), new Vector2(3.6f, 0.62f), wallMat, trimMaterial, obstacleRects);
            AddDetailedWall(wallsRoot.transform, "Wall_SE_Vert", new Vector2(6.9f, -1.25f), new Vector2(0.62f, 2.1f), wallMat, trimMaterial, obstacleRects);

            // Barreras diagonales opuestas (NE y SW) para romper líneas rectas
            AddDetailedWall(wallsRoot.transform, "Wall_NE_Bar", new Vector2(5.3f, 2.15f), new Vector2(2.8f, 0.62f), wallMat, trimMaterial, obstacleRects);
            AddDetailedWall(wallsRoot.transform, "Wall_SW_Bar", new Vector2(-5.3f, -2.35f), new Vector2(2.8f, 0.62f), wallMat, trimMaterial, obstacleRects);

            // Dos columnas esbeltas escoltando el altar central del Portal Rinnegan
            AddDetailedWall(wallsRoot.transform, "Altar_Pillar_Left", new Vector2(-2.15f, -0.1f), new Vector2(0.62f, 2.45f), wallMat, borderMaterial, obstacleRects);
            AddDetailedWall(wallsRoot.transform, "Altar_Pillar_Right", new Vector2(2.15f, -0.1f), new Vector2(0.62f, 2.45f), wallMat, borderMaterial, obstacleRects);

            // 4. Portal Dimensional Rinnegan en el santuario central
            GameObject portalObj = CreateSolidQuad(
                envRoot.transform,
                "Rinnegan_Goal_Portal",
                new Vector3(0f, -0.1f, 0.5f),
                new Vector3(1.1f, 1.1f, 1f),
                portalMaterial != null ? portalMaterial : trimMaterial);
            Renderer portalRenderer = portalObj.GetComponent<Renderer>();

            // 5. Controlador de Espejo AR + Minijuego Flocking
            GameObject managerObj = new GameObject("FlockingSwarm_Manager");
            managerObj.transform.SetParent(root.transform, false);

            ARCameraMirrorBackground arMirror = managerObj.AddComponent<ARCameraMirrorBackground>();
            for (int i = 0; i < arBackgroundRenderers.Count; i++)
            {
                arMirror.RegisterBackgroundRenderer(arBackgroundRenderers[i]);
            }

            FlockingSwarmMinigame minigame = managerObj.AddComponent<FlockingSwarmMinigame>();
            minigame.ConfigureAssets(
                ryuIdle,
                ryuWalk,
                swarmFlames,
                parryFlash,
                energyOrbs,
                superBurst,
                critSparks,
                arMirror,
                portalObj.transform,
                portalRenderer,
                obstacleRects);

            EditorUtility.SetDirty(arMirror);
            EditorUtility.SetDirty(minigame);

            // 6. Guardar escena y registrarla en Build Settings
            string directory = Path.GetDirectoryName(SCENE_PATH);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            EditorSceneManager.SaveScene(scene, SCENE_PATH);
            AddSceneToBuildSettings(SCENE_PATH);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[FlockingMinigameBuilder] Arena táctica detallada generada: " + SCENE_PATH);
            EditorUtility.DisplayDialog(
                "Escena Flocking Actualizada",
                "Se generó la arena amplia (cámara 6.4) con muros en L, pasillos, columnas del santuario central con bordes luminosos y personajes/enjambre estilizados.\n\nPresiona PLAY para probarla.",
                "¡Listo!");
        }

        private static SpriteRenderer CreateFittedBackdropLayer(
            Transform parent,
            string name,
            string spriteAssetPath,
            Vector3 position,
            float targetWidth,
            float targetHeight,
            Color tint,
            int sortingOrder)
        {
            Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(spriteAssetPath);
            if (sprite == null) return null;

            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            obj.transform.localPosition = position;

            SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.color = tint;
            sr.sortingOrder = sortingOrder;

            Vector2 size = sprite.bounds.size;
            if (size.x > 0.001f && size.y > 0.001f)
            {
                float scaleX = targetWidth / size.x;
                float scaleY = targetHeight / size.y;
                float uniformScale = Mathf.Max(scaleX, scaleY);
                obj.transform.localScale = new Vector3(uniformScale, uniformScale, 1f);
            }

            return sr;
        }

        private static void AddDetailedWall(
            Transform parent,
            string name,
            Vector2 center,
            Vector2 size,
            Material stoneMat,
            Material trimMat,
            List<Rect> rectList)
        {
            // Borde luminoso ligeramente más grande detrás del bloque de roca para relieve 2.5D
            CreateSolidQuad(parent, name + "_Trim", new Vector3(center.x, center.y, 0.35f), new Vector3(size.x + 0.12f, size.y + 0.12f, 1f), trimMat);
            CreateSolidQuad(parent, name, new Vector3(center.x, center.y, 0.20f), new Vector3(size.x, size.y, 1f), stoneMat);
            rectList.Add(new Rect(center.x - size.x * 0.5f, center.y - size.y * 0.5f, size.x, size.y));
        }

        private static Material GetOrCreateUnlitMaterial(string assetPath, Color color)
        {
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            if (existing != null)
            {
                existing.color = color;
                if (existing.HasProperty("_BaseColor")) existing.SetColor("_BaseColor", color);
                EditorUtility.SetDirty(existing);
                return existing;
            }

            string dir = Path.GetDirectoryName(assetPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Sprites/Default");

            Material mat = new Material(shader);
            mat.color = color;
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);

            AssetDatabase.CreateAsset(mat, assetPath);
            return mat;
        }

        private static GameObject CreateSolidQuad(Transform parent, string name, Vector3 pos, Vector3 scale, Material material)
        {
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            quad.transform.SetParent(parent, false);
            quad.transform.localPosition = pos;
            quad.transform.localScale = scale;

            Collider col3D = quad.GetComponent<Collider>();
            if (col3D != null) UnityEngine.Object.DestroyImmediate(col3D);

            MeshRenderer mr = quad.GetComponent<MeshRenderer>();
            if (mr != null && material != null)
            {
                mr.sharedMaterial = material;
            }

            return quad;
        }

        private static Sprite[] LoadSortedSprites(string folderPath)
        {
            List<Sprite> result = new List<Sprite>();
            if (!Directory.Exists(folderPath))
            {
                Debug.LogWarning("[FlockingMinigameBuilder] Carpeta no encontrada: " + folderPath);
                return result.ToArray();
            }

            string[] files = Directory.GetFiles(folderPath, "*.png", SearchOption.TopDirectoryOnly);
            Array.Sort(files, CompareNumericFileNames);

            for (int i = 0; i < files.Length; i++)
            {
                string assetPath = files[i].Replace("\\", "/");
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null)
                {
                    result.Add(sprite);
                }
            }

            return result.ToArray();
        }

        private static int CompareNumericFileNames(string a, string b)
        {
            string nameA = Path.GetFileNameWithoutExtension(a);
            string nameB = Path.GetFileNameWithoutExtension(b);

            if (int.TryParse(nameA, out int numA) && int.TryParse(nameB, out int numB))
            {
                return numA.CompareTo(numB);
            }

            return string.Compare(nameA, nameB, StringComparison.OrdinalIgnoreCase);
        }

        private static void AddSceneToBuildSettings(string scenePath)
        {
            EditorBuildSettingsScene[] existing = EditorBuildSettings.scenes;
            for (int i = 0; i < existing.Length; i++)
            {
                if (string.Equals(existing[i].path, scenePath, StringComparison.OrdinalIgnoreCase))
                {
                    existing[i].enabled = true;
                    EditorBuildSettings.scenes = existing;
                    return;
                }
            }

            List<EditorBuildSettingsScene> updated = new List<EditorBuildSettingsScene>(existing);
            updated.Add(new EditorBuildSettingsScene(scenePath, true));
            EditorBuildSettings.scenes = updated.ToArray();
        }
    }
}
#endif
