#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using StreetFighter3.Loading;

namespace StreetFighter3.Editor
{
    public static class SF3LoadingMinigameBuilder
    {
        private const string RYU_IDLE_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/02_Ryu/01_Movement/idle_stance";
        private const string RYU_WALK_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/02_Ryu/01_Movement/walk_forward";
        private const string RYU_DASH_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/02_Ryu/01_Movement/dash_forward";
        private const string RYU_HIT_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/02_Ryu/04_Defense_Hit/hit_standing";

        private const string KEN_IDLE_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/11_Ken/01_Movement/idle_stance";
        private const string KEN_WALK_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/11_Ken/01_Movement/walk_forward";
        private const string KEN_DASH_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/11_Ken/01_Movement/dash_forward";
        private const string KEN_ATTACK_PATH = "Assets/StreetFighter3_ThirdStrike/Characters/11_Ken/03_Specials_Supers/flamingdp";

        private const string HADOUKEN_PATH = "Assets/StreetFighter3_ThirdStrike/Effects/Projectiles_Ryu_Hadouken";

        private const string PREFAB_DIR = "Assets/StreetFighter3_ThirdStrike/Prefabs/Loading";
        private const string PREFAB_PATH = "Assets/StreetFighter3_ThirdStrike/Prefabs/Loading/LoadingScreenMinigame.prefab";
        private const string SCENE_PATH = "Assets/StreetFighter3_ThirdStrike/Scenes/LoadingScreen_Minigame.unity";

        [MenuItem("SF3 Tools/Minijuego/Generar Prefab y Escena de Carga")]
        public static void BuildAll()
        {
            EnsureDirectories();

            Debug.Log("[SF3 Builder] Iniciando construcción del Minijuego de Pantalla de Carga (Ryu vs Ken)...");

            // 1. Cargar Sprites ordenados numéricamente
            Sprite[] ryuIdle = LoadSortedSprites(RYU_IDLE_PATH);
            Sprite[] ryuWalk = LoadSortedSprites(RYU_WALK_PATH);
            Sprite[] ryuDash = LoadSortedSprites(RYU_DASH_PATH);
            Sprite[] ryuHit = LoadSortedSprites(RYU_HIT_PATH);

            Sprite[] kenIdle = LoadSortedSprites(KEN_IDLE_PATH);
            Sprite[] kenWalk = LoadSortedSprites(KEN_WALK_PATH);
            Sprite[] kenDash = LoadSortedSprites(KEN_DASH_PATH);
            Sprite[] kenAttack = LoadSortedSprites(KEN_ATTACK_PATH);

            Sprite[] hadoukenSprites = LoadSortedSprites(HADOUKEN_PATH);

            Debug.Log($"[SF3 Builder] Sprites cargados: Ryu(I:{ryuIdle.Length}, W:{ryuWalk.Length}, D:{ryuDash.Length}), Ken(I:{kenIdle.Length}, W:{kenWalk.Length}, A:{kenAttack.Length}), Hadouken({hadoukenSprites.Length})");

            // 2. Construir la jerarquía completa en memoria
            GameObject root = new GameObject("LoadingScreenMinigame");

            // Cámara 2D ortográfica
            GameObject camObj = new GameObject("LoadingCamera");
            camObj.transform.SetParent(root.transform);
            camObj.transform.localPosition = new Vector3(0f, 0f, -10f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 4.6f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.04f, 0.05f, 0.08f); // Fondo retro arcade oscuro
            camObj.AddComponent<AudioListener>();

            // Fondo visual retro arcade (Arena frame)
            CreateRetroArenaVisuals(root.transform);

            // AudioSource local
            AudioSource audioSource = root.AddComponent<AudioSource>();
            audioSource.playOnAwake = false;

            // Ryu (Jugador en esquina inferior izquierda)
            GameObject ryuObj = new GameObject("Ryu_Player");
            ryuObj.transform.SetParent(root.transform);
            ryuObj.transform.localPosition = new Vector3(-5f, -2.5f, 0f);
            SpriteRenderer ryuRenderer = ryuObj.AddComponent<SpriteRenderer>();
            ryuRenderer.sortingOrder = 5;
            if (ryuIdle.Length > 0) ryuRenderer.sprite = ryuIdle[0];
            SpriteFrameAnimator ryuAnimator = ryuObj.AddComponent<SpriteFrameAnimator>();
            LoadingPlayerRyu playerRyu = ryuObj.AddComponent<LoadingPlayerRyu>();
            playerRyu.SetFrames(ryuIdle, ryuWalk, ryuDash, ryuHit);

            // Ken (Perseguidor en esquina superior derecha)
            GameObject kenObj = new GameObject("Ken_Chaser");
            kenObj.transform.SetParent(root.transform);
            kenObj.transform.localPosition = new Vector3(5f, 2.5f, 0f);
            SpriteRenderer kenRenderer = kenObj.AddComponent<SpriteRenderer>();
            kenRenderer.sortingOrder = 5;
            kenRenderer.flipX = true; // Mirando hacia Ryu
            if (kenIdle.Length > 0) kenRenderer.sprite = kenIdle[0];
            SpriteFrameAnimator kenAnimator = kenObj.AddComponent<SpriteFrameAnimator>();
            LoadingChaserKen chaserKen = kenObj.AddComponent<LoadingChaserKen>();
            chaserKen.SetFrames(kenIdle, kenWalk, kenDash, kenAttack);
            chaserKen.SetTarget(playerRyu);

            // Coleccionable plantilla (Hadouken Orb)
            GameObject orbTemplate = new GameObject("Hadouken_Orb_Template");
            orbTemplate.transform.SetParent(root.transform);
            orbTemplate.transform.localPosition = Vector3.zero;
            SpriteRenderer orbRenderer = orbTemplate.AddComponent<SpriteRenderer>();
            orbRenderer.sortingOrder = 4;
            if (hadoukenSprites.Length > 0) orbRenderer.sprite = hadoukenSprites[0];
            SpriteFrameAnimator orbAnimator = orbTemplate.AddComponent<SpriteFrameAnimator>();
            LoadingCollectible collectible = orbTemplate.AddComponent<LoadingCollectible>();
            collectible.SetFrames(hadoukenSprites);
            orbTemplate.SetActive(false); // Plantilla desactivada

            // Generador de items
            GameObject spawnerObj = new GameObject("ItemSpawner");
            spawnerObj.transform.SetParent(root.transform);
            LoadingItemSpawner itemSpawner = spawnerObj.AddComponent<LoadingItemSpawner>();
            SetPrivateField(itemSpawner, "collectibleTemplate", collectible);
            SetPrivateField(itemSpawner, "playerRyu", playerRyu);
            SetPrivateField(itemSpawner, "chaserKen", chaserKen);

            // Coordinador del minijuego
            LoadingMinigameRunner runner = root.AddComponent<LoadingMinigameRunner>();
            SetPrivateField(runner, "playerRyu", playerRyu);
            SetPrivateField(runner, "chaserKen", chaserKen);
            SetPrivateField(runner, "itemSpawner", itemSpawner);
            SetPrivateField(runner, "localAudioSource", audioSource);

            // Crear UI Canvas
            CanvasReferences ui = BuildLoadingUI(root.transform);

            // Controlador de pantalla de carga
            LoadingScreenController controller = root.AddComponent<LoadingScreenController>();
            SetPrivateField(controller, "minigameRunner", runner);
            SetPrivateField(controller, "progressBar", ui.ProgressBar);
            SetPrivateField(controller, "progressPercentageText", ui.ProgressPercentageText);
            SetPrivateField(controller, "loadingStatusText", ui.LoadingStatusText);
            SetPrivateField(controller, "survivalTimeText", ui.SurvivalTimeText);
            SetPrivateField(controller, "scoreText", ui.ScoreText);
            SetPrivateField(controller, "bannerNotificationText", ui.BannerNotificationText);
            SetPrivateField(controller, "promptContinueText", ui.PromptContinueText);
            SetPrivateField(controller, "bannerCanvasGroup", ui.BannerCanvasGroup);

            // 3. Guardar como Prefab
            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(root, PREFAB_PATH);
            Debug.Log($"[SF3 Builder] Prefab guardado exitosamente en: {PREFAB_PATH}");

            // 4. Crear y Guardar la Escena
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            // Reinstanciar el prefab guardado en la escena
            PrefabUtility.InstantiatePrefab(savedPrefab);
            EditorSceneManager.SaveScene(scene, SCENE_PATH);
            Debug.Log($"[SF3 Builder] Escena creada y guardada exitosamente en: {SCENE_PATH}");

            // Limpieza del objeto temporal en memoria
            Object.DestroyImmediate(root);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            Debug.Log("[SF3 Builder] Construccion del Minijuego de Pantalla de Carga finalizada con exito.");
        }

        private static void CreateRetroArenaVisuals(Transform parent)
        {
            GameObject arenaVisual = new GameObject("ArenaVisualBounds");
            arenaVisual.transform.SetParent(parent);

            // Marco superior e inferior estilizado arcade
            CreateColoredBar(arenaVisual.transform, "TopBorder", new Vector3(0f, 3.8f, 0f), new Vector3(14.5f, 0.08f, 1f), new Color(0.2f, 0.5f, 0.9f, 0.6f));
            CreateColoredBar(arenaVisual.transform, "BottomBorder", new Vector3(0f, -3.8f, 0f), new Vector3(14.5f, 0.08f, 1f), new Color(0.2f, 0.5f, 0.9f, 0.6f));
            CreateColoredBar(arenaVisual.transform, "LeftBorder", new Vector3(-7f, 0f, 0f), new Vector3(0.08f, 7.6f, 1f), new Color(0.2f, 0.5f, 0.9f, 0.4f));
            CreateColoredBar(arenaVisual.transform, "RightBorder", new Vector3(7f, 0f, 0f), new Vector3(0.08f, 7.6f, 1f), new Color(0.2f, 0.5f, 0.9f, 0.4f));

            // Indicadores sutiles de esquinas
            CreateColoredBar(arenaVisual.transform, "Corner_Ryu_Indicator", new Vector3(-5.5f, -2.8f, 0f), new Vector3(1.2f, 0.05f, 1f), new Color(1f, 1f, 1f, 0.25f));
            CreateColoredBar(arenaVisual.transform, "Corner_Ken_Indicator", new Vector3(5.5f, 2.8f, 0f), new Vector3(1.2f, 0.05f, 1f), new Color(1f, 0.3f, 0.1f, 0.25f));
        }

        private static void CreateColoredBar(Transform parent, string name, Vector3 pos, Vector3 scale, Color color)
        {
            GameObject bar = new GameObject(name);
            bar.transform.SetParent(parent);
            bar.transform.localPosition = pos;
            bar.transform.localScale = scale;

            SpriteRenderer sr = bar.AddComponent<SpriteRenderer>();
            sr.color = color;
            sr.sortingOrder = 1;

            // Generar textura 1x1 blanca si no hay sprite por defecto
            Texture2D tex = new Texture2D(1, 1);
            tex.SetPixel(0, 0, Color.white);
            tex.Apply();
            Sprite dummySprite = Sprite.Create(tex, new Rect(0, 0, 1, 1), new Vector2(0.5f, 0.5f), 1f);
            sr.sprite = dummySprite;
        }

        private struct CanvasReferences
        {
            public Slider ProgressBar;
            public Text ProgressPercentageText;
            public Text LoadingStatusText;
            public Text SurvivalTimeText;
            public Text ScoreText;
            public Text BannerNotificationText;
            public Text PromptContinueText;
            public CanvasGroup BannerCanvasGroup;
        }

        private static CanvasReferences BuildLoadingUI(Transform parent)
        {
            CanvasReferences refs = new CanvasReferences();

            GameObject canvasObj = new GameObject("Loading_Canvas");
            canvasObj.transform.SetParent(parent);
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();

            Font arcadeFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (arcadeFont == null) arcadeFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            // 1. Cabecera Arcade
            GameObject headerObj = CreateUIElement("HeaderPanel", canvasObj.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -50f), new Vector2(0f, 80f));
            Text titleText = CreateUIText("TitleText", headerObj.transform, "STREET FIGHTER III: 3RD STRIKE", arcadeFont, 32, FontStyle.Bold, new Color(1f, 0.85f, 0.2f));
            SetRectTransformAnchors(titleText.rectTransform, new Vector2(0.05f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(100f, 0f), new Vector2(400f, 40f));
            titleText.alignment = TextAnchor.MiddleLeft;

            refs.LoadingStatusText = CreateUIText("LoadingStatusText", headerObj.transform, "NOW LOADING...", arcadeFont, 24, FontStyle.Bold, Color.white);
            SetRectTransformAnchors(refs.LoadingStatusText.rectTransform, new Vector2(0.05f, 0.1f), new Vector2(0.5f, 0.1f), new Vector2(100f, 0f), new Vector2(400f, 30f));
            refs.LoadingStatusText.alignment = TextAnchor.MiddleLeft;

            // 2. Estadísticas Minijuego (Top Right)
            refs.SurvivalTimeText = CreateUIText("SurvivalTimeText", headerObj.transform, "TIEMPO: 00:00", arcadeFont, 28, FontStyle.Bold, new Color(0.3f, 0.9f, 1f));
            SetRectTransformAnchors(refs.SurvivalTimeText.rectTransform, new Vector2(0.6f, 0.5f), new Vector2(0.95f, 0.5f), new Vector2(0f, 0f), new Vector2(300f, 40f));
            refs.SurvivalTimeText.alignment = TextAnchor.MiddleRight;

            refs.ScoreText = CreateUIText("ScoreText", headerObj.transform, "PUNTOS: 0000", arcadeFont, 24, FontStyle.Bold, new Color(1f, 0.8f, 0.3f));
            SetRectTransformAnchors(refs.ScoreText.rectTransform, new Vector2(0.6f, 0.1f), new Vector2(0.95f, 0.1f), new Vector2(0f, 0f), new Vector2(300f, 30f));
            refs.ScoreText.alignment = TextAnchor.MiddleRight;

            // 3. Banner Central de Notificación
            GameObject bannerObj = CreateUIElement("NotificationBanner", canvasObj.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 160f), new Vector2(800f, 70f));
            refs.BannerCanvasGroup = bannerObj.AddComponent<CanvasGroup>();
            refs.BannerNotificationText = CreateUIText("BannerText", bannerObj.transform, "¡ESCAPA DE KEN! [WASD / FLECHAS]", arcadeFont, 36, FontStyle.Bold, new Color(0.3f, 0.9f, 1f));
            refs.BannerNotificationText.alignment = TextAnchor.MiddleCenter;

            // 4. Barra Inferior con Barra de Progreso y Controles
            GameObject bottomPanel = CreateUIElement("BottomPanel", canvasObj.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 70f), new Vector2(0f, 120f));

            // Indicador de controles
            Text controlsHint = CreateUIText("ControlsHint", bottomPanel.transform, "CONTROLES: [W A S D] o [FLECHAS] para mover a Ryu | Recoge Orbes Hadouken para TURBO (+Velocidad)", arcadeFont, 18, FontStyle.Normal, new Color(0.85f, 0.85f, 0.9f));
            SetRectTransformAnchors(controlsHint.rectTransform, new Vector2(0.5f, 0.8f), new Vector2(0.5f, 0.8f), Vector2.zero, new Vector2(1200f, 30f));
            controlsHint.alignment = TextAnchor.MiddleCenter;

            // Barra de progreso (Slider)
            GameObject sliderObj = CreateUIElement("LoadingProgressBar", bottomPanel.transform, new Vector2(0.5f, 0.35f), new Vector2(0.5f, 0.35f), Vector2.zero, new Vector2(1000f, 26f));
            Slider slider = sliderObj.AddComponent<Slider>();
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.value = 0f;
            slider.interactable = false;

            // Fondo de slider
            GameObject bgObj = CreateUIElement("Background", sliderObj.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            Image bgImg = bgObj.AddComponent<Image>();
            bgImg.color = new Color(0.12f, 0.12f, 0.18f, 0.95f);

            // Área de llenado
            GameObject fillArea = CreateUIElement("Fill Area", sliderObj.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, new Vector2(-10f, 0f));
            GameObject fillObj = CreateUIElement("Fill", fillArea.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), Vector2.zero, Vector2.zero);
            Image fillImg = fillObj.AddComponent<Image>();
            fillImg.color = new Color(0.2f, 0.8f, 1f, 1f); // Cian brillante SF3
            slider.fillRect = fillObj.GetComponent<RectTransform>();

            refs.ProgressBar = slider;

            // Porcentaje
            refs.ProgressPercentageText = CreateUIText("PercentageText", sliderObj.transform, "0%", arcadeFont, 18, FontStyle.Bold, Color.white);
            SetRectTransformAnchors(refs.ProgressPercentageText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(100f, 24f));
            refs.ProgressPercentageText.alignment = TextAnchor.MiddleCenter;

            // Prompt continuar
            refs.PromptContinueText = CreateUIText("PromptContinue", bottomPanel.transform, "[ ESPACIO ] ¡PULSA PARA ENTRAR AL COMBATE!", arcadeFont, 22, FontStyle.Bold, new Color(0.2f, 1f, 0.4f));
            SetRectTransformAnchors(refs.PromptContinueText.rectTransform, new Vector2(0.5f, -0.05f), new Vector2(0.5f, -0.05f), Vector2.zero, new Vector2(800f, 30f));
            refs.PromptContinueText.alignment = TextAnchor.MiddleCenter;

            return refs;
        }

        private static GameObject CreateUIElement(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent, false);
            RectTransform rt = obj.AddComponent<RectTransform>();
            SetRectTransformAnchors(rt, anchorMin, anchorMax, anchoredPos, sizeDelta);
            return obj;
        }

        private static void SetRectTransformAnchors(RectTransform rt, Vector2 anchorMin, Vector2 anchorMax, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
        }

        private static Text CreateUIText(string name, Transform parent, string content, Font font, int size, FontStyle style, Color color)
        {
            GameObject textObj = new GameObject(name);
            textObj.transform.SetParent(parent, false);
            RectTransform rt = textObj.AddComponent<RectTransform>();
            rt.sizeDelta = new Vector2(400f, 50f);

            Text t = textObj.AddComponent<Text>();
            t.text = content;
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.raycastTarget = false;

            // Añadir contorno suave arcade
            Outline outline = textObj.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.85f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            return t;
        }

        private static Sprite[] LoadSortedSprites(string folderPath)
        {
            if (!Directory.Exists(folderPath))
            {
                Debug.LogWarning($"[SF3 Builder] No se encontró el directorio de sprites: {folderPath}");
                return new Sprite[0];
            }

            string[] files = Directory.GetFiles(folderPath, "*.png");
            System.Array.Sort(files, (a, b) =>
            {
                int na, nb;
                bool parsedA = int.TryParse(Path.GetFileNameWithoutExtension(a), out na);
                bool parsedB = int.TryParse(Path.GetFileNameWithoutExtension(b), out nb);
                if (parsedA && parsedB) return na.CompareTo(nb);
                return string.Compare(a, b);
            });

            List<Sprite> sprites = new List<Sprite>();
            foreach (string file in files)
            {
                string unityPath = file.Replace("\\", "/");
                Sprite sp = AssetDatabase.LoadAssetAtPath<Sprite>(unityPath);
                if (sp != null)
                {
                    sprites.Add(sp);
                }
            }

            return sprites.ToArray();
        }

        private static void SetPrivateField(object target, string fieldName, object value)
        {
            var field = target.GetType().GetField(fieldName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (field != null)
            {
                field.SetValue(target, value);
            }
            else
            {
                Debug.LogWarning($"[SF3 Builder] Campo no encontrado: {fieldName} en {target.GetType().Name}");
            }
        }

        private static void EnsureDirectories()
        {
            if (!Directory.Exists(PREFAB_DIR)) Directory.CreateDirectory(PREFAB_DIR);
            string sceneDir = Path.GetDirectoryName(SCENE_PATH);
            if (!Directory.Exists(sceneDir)) Directory.CreateDirectory(sceneDir);
        }
    }
}
#endif
