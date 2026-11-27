using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using StreetFighter3.Core;

namespace StreetFighter3.UI
{
    /// <summary>
    /// Controlador narrativo completo del Modo Historia (6 Capítulos jugables + Epílogo Final).
    /// Presenta una pantalla negra estilo CPS-3 con máquina de escribir para cada episodio
    /// y encadena los combates y minijuegos del proyecto de principio a fin.
    /// </summary>
    public class StoryPrologueController : MonoBehaviour
    {
        private class CampaignChapterData
        {
            public string episodeHeader;
            public string targetSceneName;
            public string bgmResourcePath;
            public string actionButtonLabel;
            public bool isEpilogue;
            public string[] paragraphs;
        }

        [Header("Escena de Combate (Fallback)")]
        [SerializeField] private string battleSceneName = "Sandbox_Sebas";
        [SerializeField] private string mainMenuSceneName = "MainMenu_Scene";

        [Header("Referencias de UI")]
        [SerializeField] private Text headerTitleText;
        [SerializeField] private Text episodeTitleText;
        [SerializeField] private Text bodyStoryText;
        [SerializeField] private Text promptIndicatorText;
        [SerializeField] private Button skipToFightButton;
        [SerializeField] private Button returnToMenuButton;
        [SerializeField] private Image blackoutFadeImage;

        [Header("Audio")]
        [SerializeField] private AudioSource bgmAudioSource;
        [SerializeField] private AudioSource sfxAudioSource;
        [SerializeField] private AudioClip typeSfx;
        [SerializeField] private AudioClip confirmSfx;
        [SerializeField] private AudioClip fightCallSfx;

        [Header("Configuración de Máquina de Escribir")]
        [SerializeField] private float charactersPerSecond = 44f;

        private readonly List<CampaignChapterData> chapters = new List<CampaignChapterData>();
        private int activeChapterIndex = 0;
        private int currentParagraphIndex = 0;
        private bool isTyping = false;
        private Coroutine typingCoroutine;
        private bool isTransitioning = false;

        private void Awake()
        {
            BuildCampaignChapters();

            if (sfxAudioSource == null) sfxAudioSource = gameObject.AddComponent<AudioSource>();
            if (bgmAudioSource == null) bgmAudioSource = gameObject.AddComponent<AudioSource>();

            if (typeSfx == null) typeSfx = Resources.Load<AudioClip>("Audio/Menu_Cursor_Select");
            if (confirmSfx == null) confirmSfx = Resources.Load<AudioClip>("Audio/Menu_Confirm_Start");
            if (fightCallSfx == null) fightCallSfx = Resources.Load<AudioClip>("Audio/SFX/06_Announcer/05_Now_Fight");

            if (skipToFightButton != null)
            {
                skipToFightButton.onClick.AddListener(StartCombatImmediate);
            }

            if (returnToMenuButton != null)
            {
                returnToMenuButton.onClick.AddListener(ReturnToMainMenu);
            }
        }

        private void Start()
        {
            if (!StoryCampaignProgress.IsCampaignActive)
            {
                StoryCampaignProgress.StartNewCampaign();
            }

            activeChapterIndex = Mathf.Clamp(StoryCampaignProgress.CurrentChapterIndex, 0, chapters.Count - 1);

            if (blackoutFadeImage != null)
            {
                blackoutFadeImage.gameObject.SetActive(true);
                blackoutFadeImage.color = new Color(0, 0, 0, 1f);
                StartCoroutine(FadeFromBlack());
            }

            LoadChapterDisplay(activeChapterIndex);
        }

        private void BuildCampaignChapters()
        {
            chapters.Clear();

            // CAPÍTULO I: JAPÓN — SUZAKU CASTLE (KEN VS RYU)
            chapters.Add(new CampaignChapterData
            {
                episodeHeader = "CAPÍTULO I / VI: LA LLAMA DEL ANSATSUKEN — JAPÓN",
                targetSceneName = "Sandbox_Sebas",
                bgmResourcePath = "Audio/BGM_Japan",
                actionButtonLabel = "⚔ ENTRAR AL COMBATE (CAP. I)",
                isEpilogue = false,
                paragraphs = new[]
                {
                    "AÑO 1999. Tras años de riguroso adiestramiento en las montañas de Japón bajo la tutela del maestro Gouken, Ryu y Ken forjaron un lazo inquebrantable a través del Ansatsuken.",
                    "Mientras Ken alcanzó la gloria en América junto a su familia, Ryu siguió el sendero solitario del peregrino ('Shugyosha'). Pero una perturbación artificial —el proyecto Aegis de Urien— está despertando la sombra del 'Satsui no Hadou' en su interior.",
                    "Ken cruza el océano hasta el Castillo Suzaku en Kioto. Sabe que solo el choque honesto de sus puños podrá despejar la duda de Ryu antes de partir hacia la amenaza:\n\n«¡Ryu! Si tus puños dudan, la oscuridad ganará. ¡Muéstrame el verdadero Hadou!»"
                }
            });

            // CAPÍTULO II: INFILTRACIÓN DEL SANTUARIO (SIGILO & WAYPOINTS)
            chapters.Add(new CampaignChapterData
            {
                episodeHeader = "CAPÍTULO II / VI: LA INFILTRACIÓN DEL SANTUARIO — SIGILO",
                targetSceneName = "minijuegowaypoint",
                bgmResourcePath = "Audio/BGM_Japan",
                actionButtonLabel = "⚡ INICIAR INFILTRACIÓN (CAP. II)",
                isEpilogue = false,
                paragraphs = new[]
                {
                    "El duelo en Suzaku Castle despeja la mente de Ryu. Ken revela la primera pista: el sindicato Olympus custodia un portal dimensional Rinnegan oculto tras las murallas de un templo vigilado por centinelas.",
                    "Un ataque frontal cerraría el portal. Ryu deberá moverse en silencio, estudiar las rutas de patrulla de los guardianes, recolectar los orbes de energía que sellan la cámara y cruzar el portal sin ser detectado."
                }
            });

            // CAPÍTULO III: CHINA — CROWDED STREET (RYU VS CHUN-LI)
            chapters.Add(new CampaignChapterData
            {
                episodeHeader = "CAPÍTULO III / VI: SOMBRAS EN SHANGHÁI — CHINA",
                targetSceneName = "Sandbox_China",
                bgmResourcePath = "Audio/BGM_China",
                actionButtonLabel = "⚔ ENTRAR AL COMBATE (CAP. III)",
                isEpilogue = false,
                paragraphs = new[]
                {
                    "Al atravesar el portal dimensional, Ryu emerge en las bulliciosas calles de Shanghái, donde Interpol investiga el contrabando de núcleos biocinéticos destinados a la fortaleza de Urien.",
                    "En medio del mercado nocturno, el rastro energético desata un enfrentamiento inevitable para demostrar quién posee la determinación necesaria para llegar hasta la cripta de Olympus:\n\n«¡No dejaré que nadie caiga en la trampa de Urien sin probar primero su espíritu marcial!»"
                }
            });

            // CAPÍTULO IV: HONG KONG — NEON SIEGE (BALÍSTICA 2D)
            chapters.Add(new CampaignChapterData
            {
                episodeHeader = "CAPÍTULO IV / VI: ASEDIO EN LAS AZOTEAS — HONG KONG",
                targetSceneName = "NeonSiege",
                bgmResourcePath = "Audio/BGM_China",
                actionButtonLabel = "🔥 INICIAR ASEDIO (CAP. IV)",
                isEpilogue = false,
                paragraphs = new[]
                {
                    "Con las coordenadas obtenidas en Shanghái, Ryu asciende a las azoteas de neón de Hong Kong. Olympus ha levantado repetidores protegidos por barreras Aegis que drenan la energía de la ciudad.",
                    "Desde lo alto de los edificios, Ryu concentra su Hadou en disparos parabólicos de precisión para destruir las torretas y abrir paso hacia el corazón del Mediterráneo."
                }
            });

            // CAPÍTULO V: TORMENTA DE GOU-HADOU (FLOCKING & PARRY SWARM)
            chapters.Add(new CampaignChapterData
            {
                episodeHeader = "CAPÍTULO V / VI: LA TORMENTA DEL ENJAMBRE — FLOCKING",
                targetSceneName = "FlockingMinigame",
                bgmResourcePath = "Audio/BGM_Japan",
                actionButtonLabel = "🛡 ENFRENTAR ENJAMBRE (CAP. V)",
                isEpilogue = false,
                paragraphs = new[]
                {
                    "Al caer los repetidores de Hong Kong, la energía corrupta liberada toma forma como una tormenta colectiva de Gou-Hadou oscuros que se mueven como un solo organismo vivo para rodear a Ryu.",
                    "Para sobrevivir al enjambre y purificar la brecha hacia la Tumba Olímpica, Ryu deberá dominar el arte supremo del Parry (ESPACIO) y absorber 5 orbes de energía Denjin antes de ser consumido."
                }
            });

            // CAPÍTULO VI: GRECIA — OLYMPIAN TOMB (BATALLA FINAL)
            chapters.Add(new CampaignChapterData
            {
                episodeHeader = "CAPÍTULO VI / VI (FINAL): LA CRIPTA DEL TITÁN — GRECIA",
                targetSceneName = "Sandbox_Tomb",
                bgmResourcePath = "Audio/BGM_Japan",
                actionButtonLabel = "👑 BATALLA FINAL (CAP. VI)",
                isEpilogue = false,
                paragraphs = new[]
                {
                    "Tras superar la tormenta del enjambre, Ryu desciende finalmente a la Tumba Olímpica sumergida en el Mar Mediterráneo, donde el núcleo Aegis vibra al máximo de su poder.",
                    "Todo su entrenamiento, cada combate y cada prueba lo han traído hasta este último enfrentamiento. El equilibrio del Hadou se decide aquí y ahora:\n\n«¡El verdadero poder no nace de dominar a otros, sino de superarse a uno mismo! ¡Aquí termina todo!»"
                }
            });

            // EPÍLOGO FINAL: VICTORIA DE CAMPAÑA
            chapters.Add(new CampaignChapterData
            {
                episodeHeader = "EPÍLOGO: EL CAMINO DEL VERDADERO GUERRERO — FIN",
                targetSceneName = "MainMenu_Scene",
                bgmResourcePath = "Audio/BGM_Japan",
                actionButtonLabel = "🏆 VOLVER AL MENÚ PRINCIPAL",
                isEpilogue = true,
                paragraphs = new[]
                {
                    "El núcleo Aegis se fragmenta en mil destellos de luz azulada y la calma regresa al flujo del Hadou. La sombra del Satsui no Hadou se disipa por completo.",
                    "Al amanecer, junto a las costas del Mediterráneo, Ken observa a lo lejos la silueta de su hermano de armas reanudar su viaje con una sonrisa serena.",
                    "El sendero del verdadero artista marcial nunca termina... pero hoy, los puños de la justicia prevalecieron.\n\n¡GRACIAS POR COMPLETAR EL MODO HISTORIA DE KINECT STRIKE 2D!"
                }
            });
        }

        private void LoadChapterDisplay(int chapterIdx)
        {
            activeChapterIndex = Mathf.Clamp(chapterIdx, 0, chapters.Count - 1);
            StoryCampaignProgress.SetChapter(activeChapterIndex);
            currentParagraphIndex = 0;

            CampaignChapterData chapter = chapters[activeChapterIndex];
            battleSceneName = chapter.targetSceneName;

            if (headerTitleText != null)
            {
                headerTitleText.text = chapter.isEpilogue
                    ? "KINECT STRIKE 2D — CAMPAÑA COMPLETADA"
                    : "MODO HISTORIA — [←/→] CAMBIAR CAPÍTULO";
            }

            if (skipToFightButton != null)
            {
                Text btnText = skipToFightButton.GetComponentInChildren<Text>();
                if (btnText != null) btnText.text = chapter.actionButtonLabel;
            }

            PlayChapterBgm(chapter.bgmResourcePath);
            DisplayParagraph(0);
        }

        private void PlayChapterBgm(string resourcePath)
        {
            if (bgmAudioSource == null) return;
            AudioClip bgm = Resources.Load<AudioClip>(resourcePath) ?? Resources.Load<AudioClip>("Audio/BGM_Japan");
            if (bgm != null && bgmAudioSource.clip != bgm)
            {
                bgmAudioSource.clip = bgm;
                bgmAudioSource.loop = true;
                bgmAudioSource.volume = 0.35f;
                bgmAudioSource.Play();
            }
        }

        private void Update()
        {
            if (isTransitioning) return;

            // [ENTER / ESPACIO] Avanzar o completar máquina de escribir
            if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.KeypadEnter))
            {
                OnAdvancePressed();
            }

            // [← / →] Permitir saltar entre capítulos en la pantalla de Historia (útil para pruebas y exposición)
            if (Input.GetKeyDown(KeyCode.RightArrow))
            {
                PlaySFX(confirmSfx);
                LoadChapterDisplay((activeChapterIndex + 1) % chapters.Count);
            }
            else if (Input.GetKeyDown(KeyCode.LeftArrow))
            {
                PlaySFX(confirmSfx);
                LoadChapterDisplay((activeChapterIndex - 1 + chapters.Count) % chapters.Count);
            }

            // [ESC / S] Saltar directamente a la misión/combate del capítulo actual
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.S))
            {
                StartCombatImmediate();
            }

            // [M] Volver al Menú Principal
            if (Input.GetKeyDown(KeyCode.M))
            {
                ReturnToMainMenu();
            }

            if (promptIndicatorText != null)
            {
                float alpha = 0.5f + Mathf.PingPong(Time.unscaledTime * 2.5f, 0.5f);
                Color c = promptIndicatorText.color;
                c.a = alpha;
                promptIndicatorText.color = c;
            }
        }

        public void OnAdvancePressed()
        {
            CampaignChapterData chapter = chapters[activeChapterIndex];

            if (isTyping)
            {
                if (typingCoroutine != null) StopCoroutine(typingCoroutine);
                bodyStoryText.text = chapter.paragraphs[currentParagraphIndex];
                isTyping = false;
                UpdatePromptText();
            }
            else
            {
                if (currentParagraphIndex < chapter.paragraphs.Length - 1)
                {
                    PlaySFX(confirmSfx);
                    currentParagraphIndex++;
                    DisplayParagraph(currentParagraphIndex);
                }
                else
                {
                    StartCombatImmediate();
                }
            }
        }

        private void DisplayParagraph(int index)
        {
            CampaignChapterData chapter = chapters[activeChapterIndex];
            if (index < 0 || index >= chapter.paragraphs.Length) return;

            if (episodeTitleText != null)
            {
                episodeTitleText.text = $"{chapter.episodeHeader}  ({index + 1} / {chapter.paragraphs.Length})";
            }

            if (typingCoroutine != null) StopCoroutine(typingCoroutine);
            typingCoroutine = StartCoroutine(TypewriterRoutine(chapter.paragraphs[index]));
        }

        private IEnumerator TypewriterRoutine(string fullText)
        {
            isTyping = true;
            bodyStoryText.text = "";
            UpdatePromptText();

            float delay = 1f / charactersPerSecond;
            int sfxCounter = 0;

            for (int i = 0; i < fullText.Length; i++)
            {
                bodyStoryText.text += fullText[i];

                sfxCounter++;
                if (sfxCounter % 3 == 0 && typeSfx != null && sfxAudioSource != null && !char.IsWhiteSpace(fullText[i]))
                {
                    sfxAudioSource.PlayOneShot(typeSfx, 0.35f);
                }

                if (fullText[i] == '.' || fullText[i] == '!' || fullText[i] == '?')
                {
                    yield return new WaitForSeconds(0.24f);
                }
                else if (fullText[i] == ',')
                {
                    yield return new WaitForSeconds(0.10f);
                }
                else
                {
                    yield return new WaitForSeconds(delay);
                }
            }

            isTyping = false;
            UpdatePromptText();
        }

        private void UpdatePromptText()
        {
            if (promptIndicatorText == null) return;
            CampaignChapterData chapter = chapters[activeChapterIndex];

            if (isTyping)
            {
                promptIndicatorText.text = "[ESPACIO/ENTER] Mostrar todo | [←/→] Elegir Capítulo | [ESC/S] Jugar ya | [M] Menú";
                promptIndicatorText.color = new Color(0.7f, 0.7f, 0.7f, 1f);
            }
            else if (currentParagraphIndex < chapter.paragraphs.Length - 1)
            {
                promptIndicatorText.text = ">> PRESIONA [ESPACIO / ENTER] PARA CONTINUAR >>";
                promptIndicatorText.color = new Color(1f, 0.85f, 0.2f, 1f);
            }
            else if (chapter.isEpilogue)
            {
                promptIndicatorText.text = "🏆 PRESIONA [ESPACIO / ENTER] PARA VOLVER AL MENÚ PRINCIPAL 🏆";
                promptIndicatorText.color = new Color(1f, 0.88f, 0.2f, 1f);
            }
            else
            {
                promptIndicatorText.text = "⚔ ¡PRESIONA [ESPACIO / ENTER] PARA INICIAR EL CAPÍTULO! ⚔";
                promptIndicatorText.color = new Color(0.2f, 0.95f, 1f, 1f);
            }
        }

        public void StartCombatImmediate()
        {
            if (isTransitioning) return;
            isTransitioning = true;

            CampaignChapterData chapter = chapters[activeChapterIndex];
            if (chapter.isEpilogue)
            {
                StoryCampaignProgress.ExitCampaign();
            }

            PlaySFX(fightCallSfx != null ? fightCallSfx : confirmSfx);
            StartCoroutine(TransitionToSceneRoutine(chapter.targetSceneName));
        }

        private IEnumerator TransitionToSceneRoutine(string targetScene)
        {
            float duration = 0.85f;
            float elapsed = 0f;

            if (blackoutFadeImage != null)
            {
                blackoutFadeImage.gameObject.SetActive(true);
                while (elapsed < duration)
                {
                    elapsed += Time.deltaTime;
                    float t = Mathf.Clamp01(elapsed / duration);
                    blackoutFadeImage.color = new Color(0, 0, 0, t);
                    if (bgmAudioSource != null) bgmAudioSource.volume = Mathf.Lerp(0.35f, 0f, t);
                    yield return null;
                }
            }
            else
            {
                yield return new WaitForSeconds(0.4f);
            }

            Time.timeScale = 1f;
            SceneManager.LoadScene(string.IsNullOrEmpty(targetScene) ? battleSceneName : targetScene);
        }

        public void ReturnToMainMenu()
        {
            if (isTransitioning) return;
            isTransitioning = true;
            StoryCampaignProgress.ExitCampaign();
            Time.timeScale = 1f;
            SceneManager.LoadScene(mainMenuSceneName);
        }

        private IEnumerator FadeFromBlack()
        {
            float duration = 0.65f;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = 1f - Mathf.Clamp01(elapsed / duration);
                if (blackoutFadeImage != null)
                {
                    blackoutFadeImage.color = new Color(0, 0, 0, t);
                }
                yield return null;
            }
            if (blackoutFadeImage != null) blackoutFadeImage.gameObject.SetActive(false);
        }

        private void PlaySFX(AudioClip clip)
        {
            if (clip != null && sfxAudioSource != null)
            {
                sfxAudioSource.PlayOneShot(clip, 0.85f);
            }
        }
    }
}
