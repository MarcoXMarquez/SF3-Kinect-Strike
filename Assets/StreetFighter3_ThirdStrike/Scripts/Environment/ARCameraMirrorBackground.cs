using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace StreetFighter3.Environment
{
    /// <summary>
    /// Controlador autónomo de Realidad Aumentada en Modo Espejo usando WebCamTexture nativo de Unity.
    /// - 100% compatible con Unity Editor y ejecutable Windows Standalone (.exe).
    /// - No interfiere con Azure Kinect (DepthMode) ni con la física/hitboxes del combate.
    /// - Oculta únicamente los renderers visuales del fondo (Stage_* o lista explícita) dejando intactos los colliders.
    /// </summary>
    public class ARCameraMirrorBackground : MonoBehaviour
    {
        [Header("Controles y Configuración")]
        [SerializeField] private KeyCode toggleKey = KeyCode.F8;
        [SerializeField] private KeyCode switchCameraKey = KeyCode.F9;
        [SerializeField] private bool enableKeyboardToggle = true;
        [SerializeField] private bool startActive = false;
        [SerializeField] private bool mirrorHorizontal = true;
        [SerializeField] private int requestedWidth = 1280;
        [SerializeField] private int requestedHeight = 720;
        [SerializeField] private int requestedFps = 30;
        [SerializeField] private float canvasPlaneDistance = 20f;
        [SerializeField] private int canvasSortingOrder = -1000;

        private static readonly string[] VirtualCameraKeywords =
        {
            "virtual", "eshare", "obs", "snap", "manycam", "droidcam",
            "ndi", "splitcam", "xsplit", "epoccam", "iriun", "camo"
        };

        [Header("Objetos de Fondo a Ocultar en Modo AR (Opcional)")]
        [Tooltip("Si se deja vacío, busca automáticamente SpriteRenderers y MeshRenderers dentro de raíces 'Stage_*' o 'ArenaBackground'.")]
        [SerializeField] private List<Renderer> explicitBackgroundRenderers = new List<Renderer>();

        private Camera targetCamera;
        private WebCamTexture webCamTexture;
        private GameObject arCanvasObject;
        private RawImage arRawImage;
        private AspectRatioFitter aspectFitter;

        private readonly List<Renderer> cachedStageRenderers = new List<Renderer>();
        private readonly List<bool> originalRendererStates = new List<bool>();
        private bool stageRenderersCached = false;

        private bool isARActive = false;
        private int activeCameraIndex = -1;
        private string activeCameraName = string.Empty;
        private string statusBannerMessage = string.Empty;
        private float statusBannerTimer = 0f;
        private GUIStyle cachedBannerStyle;

        public bool IsARActive => isARActive;
        public string ActiveCameraName => activeCameraName;

        private void Awake()
        {
            targetCamera = Camera.main;
            if (targetCamera == null)
            {
                targetCamera = FindFirstObjectByType<Camera>();
            }
        }

        private void Start()
        {
            CacheStageRenderers();
            if (startActive)
            {
                SetARMode(true);
            }
        }

        private void Update()
        {
            if (enableKeyboardToggle && Input.GetKeyDown(toggleKey))
            {
                ToggleARMode();
            }

            if (enableKeyboardToggle && isARActive && Input.GetKeyDown(switchCameraKey))
            {
                SwitchToNextCamera();
            }

            if (isARActive && webCamTexture != null && webCamTexture.isPlaying && webCamTexture.width > 16)
            {
                UpdateVideoAspectAndMirror();
            }

            if (statusBannerTimer > 0f)
            {
                statusBannerTimer -= Time.unscaledDeltaTime;
            }
        }

        /// <summary>
        /// Permite registrar manualmente renderers de fondo (útil para builders de minijuegos).
        /// </summary>
        public void RegisterBackgroundRenderer(Renderer rendererToHide)
        {
            if (rendererToHide == null) return;
            if (!explicitBackgroundRenderers.Contains(rendererToHide))
            {
                explicitBackgroundRenderers.Add(rendererToHide);
                stageRenderersCached = false;
            }
        }

        public void ToggleARMode()
        {
            SetARMode(!isARActive);
        }

        public void SetARMode(bool active)
        {
            if (active == isARActive) return;

            if (active)
            {
                if (!StartWebcamFeed())
                {
                    isARActive = false;
                    ShowBanner("MODO AR: No se detectó cámara disponible (se mantiene fondo 2D)", 3.5f);
                    return;
                }

                CacheStageRenderers();
                SetStageRenderersVisible(false);
                if (arCanvasObject != null) arCanvasObject.SetActive(true);
                isARActive = true;
                ShowBanner("MODO ESPEJO AR (" + activeCameraName + ") — [F8] Off | [F9] Cambiar Cámara", 3.5f);
            }
            else
            {
                StopWebcamFeed();
                if (arCanvasObject != null) arCanvasObject.SetActive(false);
                SetStageRenderersVisible(true);
                isARActive = false;
                ShowBanner("MODO ESPEJO AR DESACTIVADO", 2.0f);
            }
        }

        private static bool IsVirtualCamera(string deviceName)
        {
            if (string.IsNullOrEmpty(deviceName)) return false;
            string lower = deviceName.ToLowerInvariant();
            for (int i = 0; i < VirtualCameraKeywords.Length; i++)
            {
                if (lower.Contains(VirtualCameraKeywords[i])) return true;
            }
            return false;
        }

        private static int ScoreCameraDevice(WebCamDevice device)
        {
            string lower = (device.name ?? string.Empty).ToLowerInvariant();
            if (IsVirtualCamera(lower)) return -100;

            int score = 10;
            if (device.isFrontFacing) score += 20;
            if (lower.Contains("usb") || lower.Contains("uvc") || lower.Contains("integrated") || lower.Contains("webcam") || lower.Contains("hd")) score += 30;
            if (lower.Contains("kinect")) score += 15; // Válida si la webcam integrada no existe o con [F9]
            return score;
        }

        public void SwitchToNextCamera()
        {
            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices == null || devices.Length <= 1)
            {
                ShowBanner("Solo hay 1 cámara disponible (" + activeCameraName + ")", 2.2f);
                return;
            }

            int start = activeCameraIndex >= 0 ? activeCameraIndex : 0;
            for (int step = 1; step <= devices.Length; step++)
            {
                int candidate = (start + step) % devices.Length;
                if (IsVirtualCamera(devices[candidate].name) && devices.Length > 2) continue;

                if (StartWebcamFeedByIndex(candidate))
                {
                    ShowBanner("CÁMARA AR: " + activeCameraName + " — [F9] Siguiente | [F8] Off", 3.0f);
                    return;
                }
            }
        }

        private bool StartWebcamFeed()
        {
            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices == null || devices.Length == 0)
            {
                Debug.LogWarning("[ARCameraMirrorBackground] No se encontraron cámaras WebCamTexture disponibles.");
                return false;
            }

            int bestIndex = 0;
            int bestScore = int.MinValue;
            for (int i = 0; i < devices.Length; i++)
            {
                int score = ScoreCameraDevice(devices[i]);
                if (score > bestScore)
                {
                    bestScore = score;
                    bestIndex = i;
                }
            }

            return StartWebcamFeedByIndex(bestIndex);
        }

        private bool StartWebcamFeedByIndex(int deviceIndex)
        {
            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices == null || deviceIndex < 0 || deviceIndex >= devices.Length) return false;

            string selectedDevice = devices[deviceIndex].name;

            EnsureARCanvas();
            if (arRawImage == null)
            {
                Debug.LogWarning("[ARCameraMirrorBackground] No se pudo inicializar el Canvas de AR.");
                return false;
            }

            if (webCamTexture != null)
            {
                if (webCamTexture.isPlaying) webCamTexture.Stop();
                Destroy(webCamTexture);
                webCamTexture = null;
            }

            activeCameraIndex = deviceIndex;
            activeCameraName = selectedDevice;
            webCamTexture = new WebCamTexture(selectedDevice, requestedWidth, requestedHeight, requestedFps);
            arRawImage.texture = webCamTexture;
            arRawImage.color = Color.white;
            webCamTexture.Play();

            if (!webCamTexture.isPlaying)
            {
                Debug.LogWarning("[ARCameraMirrorBackground] La cámara no pudo iniciar reproducción.");
                return false;
            }

            UpdateVideoAspectAndMirror();
            return true;
        }

        private void StopWebcamFeed()
        {
            if (webCamTexture != null)
            {
                if (webCamTexture.isPlaying)
                {
                    webCamTexture.Stop();
                }
                Destroy(webCamTexture);
                webCamTexture = null;
            }

            if (arRawImage != null)
            {
                arRawImage.texture = null;
            }
        }

        private void EnsureARCanvas()
        {
            if (arCanvasObject != null) return;

            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null) targetCamera = FindFirstObjectByType<Camera>();
            }
            if (targetCamera == null) return;

            arCanvasObject = new GameObject("AR_Mirror_Background_Canvas");
            arCanvasObject.transform.SetParent(transform, false);

            Canvas canvas = arCanvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = targetCamera;
            canvas.planeDistance = Mathf.Clamp(canvasPlaneDistance, targetCamera.nearClipPlane + 1f, targetCamera.farClipPlane - 1f);
            canvas.sortingLayerName = "Background_Sky";
            canvas.sortingOrder = canvasSortingOrder;

            GameObject rawImgObj = new GameObject("AR_Video_Feed");
            rawImgObj.transform.SetParent(arCanvasObject.transform, false);

            RectTransform rect = rawImgObj.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            arRawImage = rawImgObj.AddComponent<RawImage>();
            arRawImage.raycastTarget = false;

            aspectFitter = rawImgObj.AddComponent<AspectRatioFitter>();
            aspectFitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            aspectFitter.aspectRatio = 16f / 9f;

            arCanvasObject.SetActive(false);
        }

        private void UpdateVideoAspectAndMirror()
        {
            if (arRawImage == null || webCamTexture == null) return;

            float ratio = (float)webCamTexture.width / Mathf.Max(1, webCamTexture.height);
            if (aspectFitter != null && ratio > 0.1f)
            {
                aspectFitter.aspectRatio = ratio;
            }

            float scaleX = mirrorHorizontal ? -1f : 1f;
            float scaleY = webCamTexture.videoVerticallyMirrored ? -1f : 1f;
            arRawImage.rectTransform.localScale = new Vector3(scaleX, scaleY, 1f);
            arRawImage.rectTransform.localEulerAngles = new Vector3(0f, 0f, -webCamTexture.videoRotationAngle);
        }

        private void CacheStageRenderers()
        {
            if (stageRenderersCached) return;

            cachedStageRenderers.Clear();
            originalRendererStates.Clear();

            if (explicitBackgroundRenderers.Count > 0)
            {
                for (int i = 0; i < explicitBackgroundRenderers.Count; i++)
                {
                    Renderer r = explicitBackgroundRenderers[i];
                    if (r != null)
                    {
                        cachedStageRenderers.Add(r);
                        originalRendererStates.Add(r.enabled);
                    }
                }
            }
            else
            {
                GameObject[] roots = gameObject.scene.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject root = roots[i];
                    if (root == null) continue;

                    if (root.name.StartsWith("Stage_"))
                    {
                        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
                        for (int j = 0; j < renderers.Length; j++)
                        {
                            if (renderers[j] != null)
                            {
                                cachedStageRenderers.Add(renderers[j]);
                                originalRendererStates.Add(renderers[j].enabled);
                            }
                        }
                    }
                    else
                    {
                        Transform arenaBg = root.transform.Find("Environment/ArenaBackground");
                        if (arenaBg != null && arenaBg.TryGetComponent(out Renderer bgRenderer))
                        {
                            cachedStageRenderers.Add(bgRenderer);
                            originalRendererStates.Add(bgRenderer.enabled);
                        }
                    }
                }
            }

            stageRenderersCached = true;
        }

        private void SetStageRenderersVisible(bool visible)
        {
            for (int i = 0; i < cachedStageRenderers.Count; i++)
            {
                Renderer r = cachedStageRenderers[i];
                if (r != null)
                {
                    r.enabled = visible ? originalRendererStates[i] : false;
                }
            }
        }

        private void ShowBanner(string message, float duration)
        {
            statusBannerMessage = message;
            statusBannerTimer = duration;
        }

        private void OnGUI()
        {
            if (statusBannerTimer <= 0f || string.IsNullOrEmpty(statusBannerMessage)) return;

            if (cachedBannerStyle == null)
            {
                cachedBannerStyle = new GUIStyle(GUI.skin.label)
                {
                    fontSize = 15,
                    fontStyle = FontStyle.Bold,
                    alignment = TextAnchor.MiddleCenter
                };
                cachedBannerStyle.normal.textColor = new Color(0.25f, 0.95f, 1f, 1f);
            }

            float width = Mathf.Min(Screen.width - 40f, 760f);
            Rect boxRect = new Rect((Screen.width - width) * 0.5f, 92f, width, 34f);

            Color prevColor = GUI.color;
            GUI.color = new Color(0.03f, 0.05f, 0.09f, 0.85f);
            GUI.DrawTexture(boxRect, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(boxRect, statusBannerMessage, cachedBannerStyle);
            GUI.color = prevColor;
        }

        private void OnDisable()
        {
            StopWebcamFeed();
        }

        private void OnDestroy()
        {
            StopWebcamFeed();
        }
    }
}
