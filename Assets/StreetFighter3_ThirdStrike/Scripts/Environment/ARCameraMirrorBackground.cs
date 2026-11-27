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
        [SerializeField] private bool enableKeyboardToggle = true;
        [SerializeField] private bool startActive = false;
        [SerializeField] private bool mirrorHorizontal = true;
        [SerializeField] private int requestedWidth = 1280;
        [SerializeField] private int requestedHeight = 720;
        [SerializeField] private int requestedFps = 30;
        [SerializeField] private float canvasPlaneDistance = 20f;
        [SerializeField] private int canvasSortingOrder = -1000;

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
                ShowBanner("MODO ESPEJO AR ACTIVADO (" + activeCameraName + ") — [F8] Desactivar", 2.8f);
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

        private bool StartWebcamFeed()
        {
            WebCamDevice[] devices = WebCamTexture.devices;
            if (devices == null || devices.Length == 0)
            {
                Debug.LogWarning("[ARCameraMirrorBackground] No se encontraron cámaras WebCamTexture disponibles.");
                return false;
            }

            // Seleccionar preferentemente la cámara frontal / integrada para evitar conflictos con sensores externos
            string selectedDevice = devices[0].name;
            for (int i = 0; i < devices.Length; i++)
            {
                if (devices[i].isFrontFacing)
                {
                    selectedDevice = devices[i].name;
                    break;
                }
            }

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

            float width = Mathf.Min(Screen.width - 40f, 680f);
            Rect boxRect = new Rect((Screen.width - width) * 0.5f, 18f, width, 34f);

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
