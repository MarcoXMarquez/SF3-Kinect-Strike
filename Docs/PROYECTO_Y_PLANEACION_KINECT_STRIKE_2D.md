# KINECT STRIKE 2D — Información General del Proyecto y Planeación

> **Universidad Nacional de San Agustín de Arequipa (UNSA)**  
> Facultad de Ingeniería de Producción y Servicios · Escuela Profesional de Ingeniería de Sistemas  
> **Asignatura:** Laboratorio de Desarrollo de Software para Juegos  
> **Docentes Asesores:** Dr. José Sulla Torres · Mg. Roxana Limache  
> **Fecha de Sustentación Final Planificada:** Martes 1 de diciembre de 2026

---

## 1. Equipo Desarrollador y Propiedad de Módulos

El proyecto aplica una regla de **propiedad estricta de extremo a extremo (100% End-to-End)** por personaje y subsistema para eliminar bloqueos y conflictos de integración en Unity:

| Integrante | Correo Institucional | Personaje Asignado | Responsabilidad Principal en el Motor |
| :--- | :--- | :---: | :--- |
| **Marquez Herrera, Marco** *(Lead)* | `mmarquezhe@unsa.edu.pe` | **Ryu** (`02_Ryu`) | Máquina de estados de combate, colisiones (`Hitbox`/`Hurtbox`), Modo Historia e IA Adaptativa (ML-Agents / PyTorch). |
| **Puma Apaza, Sebastian** | `spumaap@unsa.edu.pe` | **Ken** (`01_Ken`) | Escenarios 2.5D con Parallax (Japón, China, Grecia), Física Predictiva Balística (*Neon Siege*), VFX y `SF3SoundManager`. |
| **Callo Quispe, Kevin** | `kcalloc@unsa.edu.pe` | **Chun-Li** (`03_ChunLi`) | Pipeline Azure Kinect DK en GPU, filtrado 3D, clasificador ML de 7 poses, red UDP, `IFighterInput`, UI/HUD y SQLite. |

---

## 2. Descripción General del Proyecto

**KINECT STRIKE 2D** es un videojuego de combate bidimensional en tiempo real desarrollado en **Unity 6 (C#)** que fusiona la precisión cuadro a cuadro del combate arcade clásico (**100 PPU** y animaciones a **14 FPS**) con tres pilares de ingeniería de software para videojuegos:

1. **Interacción Somatosensorial 3D sin Mandos (Azure Kinect DK + Machine Learning):** Captura el esqueleto humano de 32 articulaciones a **30 FPS** sobre GPU dedicada (**NVIDIA GeForce RTX 3050**, DirectML), filtra el ruido óptico Time-of-Flight (ToF) sin introducir retardo en golpes rápidos y traduce **7 poses corporales definidas** en animaciones exactas 1 a 1 del personaje en pantalla con una latencia total de **18.49 ms**.
2. **Navegación Autónoma por Grafos de Waypoints y Sigilo (FSM):** Agentes centinelas autónomos gobernados por máquinas de estados finitos de 4 fases sobre circuitos cíclicos (`Loop`) y bidireccionales (`PingPong`), complementados con comportamientos de dirección (*Steering Behaviors*: `Seek` y `Wander`).
3. **Física Predictiva y Balística Determinista Discreta:** Motor de puntería y predicción espaciotemporal (*Neon Siege*) que modela de forma exacta el integrador **Euler semi-implícito de Box2D** ($\Delta t = 0.02\text{ s}$) para anular la deriva numérica respecto a las ecuaciones continuas e interceptar blancos móviles con escudos periódicos.

### Stack Tecnológico Principal

* **Motor de Juego y Física:** Unity 6 (C#), Física 2D Box2D a paso fijo $\Delta t = 0.02\text{ s}$ (50 Hz), Shaders HLSL personalizados (`RinneganPortal2D`, `RockStone2D`, `SF3ChromaKeySprite`).
* **Hardware y Percepción 3D:** Sensor **Azure Kinect DK** (`NFOV_UNBINNED` a 30 FPS), Azure Kinect Sensor SDK (`k4a.dll`) y Body Tracking SDK (`k4abt.dll`) con inferencia DNN (`dnn_model_2_0_lite_op11.onnx`) acelerada en GPU vía **DirectML / CUDA**.
* **Machine Learning e Interoperabilidad:** Python 3.11+, `NumPy`, `scikit-learn` (Random Forest de 200 árboles sobre 44 atributos geométricos invariantes a la velocidad), exportación **ONNX** y puente asíncrono de datagramas **UDP JSON** (`127.0.0.1:5005`) hacia Unity.

---

## 3. Arquitectura Técnica y Convenciones de Ingeniería

1. **Estándar Pixel-Perfect (`100 PPU`) y Cadencia de `14 FPS`:**
   * Todos los sprites se importan automáticamente mediante `SF3AutoSpriteImporter.cs` con `Pixels Per Unit = 100`, `Filter Mode = Point (no filter)`, sin compresión y pivote `BottomCenter` ($X = 0.5, Y = 0$, nivel de suelo exacto).
   * Todas las secuencias de animación operan a **14 FPS** sin asignaciones de memoria por cuadro (`Zero-GC` en `SpriteFrameAnimator.cs`).
2. **Control de Animación Desacoplado (Sin "Telaraña" en Mecanim):**
   * Se prohíben las transiciones con `Has Exit Time` para ataques. Los estados se invocan directamente en el fotograma 1 mediante `animator.Play(clipName, 0, 0f)`.
3. **Separación Raíz Física vs. Representación Visual:**
   * El objeto raíz controla posición física $(X, Y)$, `Rigidbody2D` y `Pushbox`; el hijo `Visuals` aloja `SpriteRenderer` y `Animator`, permitiendo invertir la orientación visual (`flipX`) sin alterar el marco de referencia métrico del sensor Kinect.
4. **Desacoplamiento de Entrada (`IFighterInput`):**
   * Los luchadores consumen únicamente el contrato `IFighterInput`, permitiendo conmutar de forma transparente entre **Teclado** (`KeyboardFighterInput`), **Azure Kinect DK** (`KinectFighterInput`) o **IA Autónoma** sin modificar la lógica de combate.

### Taxonomía de Directorios del Proyecto

```text
SF3-Kinect-Strike/
├── Assets/StreetFighter3_ThirdStrike/
│   ├── Characters/          # Sprites organizados por luchador y 7 categorías de animación
│   ├── Minigames/NeonSiege/ # Motor de física predictiva y balística discreta (SiegeBallistics.cs)
│   ├── Prefabs/             # Prefabs aislados por desarrollador (Luchadores y Arenas)
│   ├── Scenes/              # MainMenu, StoryMode, Sandboxes de combate y minijuegowaypoint
│   ├── Shaders/             # RinneganPortal2D, RockStone2D y SF3ChromaKeySprite
│   └── Scripts/
│       ├── Core/            # Estado global y física base
│       ├── Combat/          # DuelFighter, JapanDuel, FighterHitbox, FighterHurtbox
│       ├── Input/           # IFighterInput, KinectUDPReceiver, KinectFighterInput, KinectFilters/
│       ├── AI/              # WaypointCircuit, WaypointPatrolNPC y Steering/ (Seek, Wander)
│       ├── Environment/     # ParallaxBackground y AnimatedSpriteProp
│       ├── Audio/           # SF3SoundManager
│       ├── UI/              # MainMenuController, FightHUD, LoadingScreen, TenkaichiDialogueManager
│       └── Editor/          # Constructores automatizados de escenas, etapas y clips a 14 FPS
├── Tools/
│   ├── kinect_stabilizer/   # Guardia GPU RTX 3050, filtros 3D, plano de suelo RANSAC y pipeline async
│   ├── test_live_kinect_classifier.py  # Clasificador en vivo de las 7 poses + transmisor UDP
│   ├── gesture_feature_extractor.py    # Extractor de los 44 descriptores geométricos estáticos
│   └── train_gesture_classifier.py     # Entrenamiento GroupKFold (14 sujetos) + exportación ONNX
├── Devs/                    # Contexto técnico vivo y las 36 especificaciones de tareas (Sprints 1–6)
└── Docs/                    # Informe técnico, artículo IEEE y presentaciones de avance
```

---

## 4. Avance Consolidado por Entregas

### 4.1 Resumen de la Primera Entrega (Base Consolidada)
* **Núcleo de Combate 2D:** Importador automático `100 PPU`, animaciones a `14 FPS`, sistema modular de `FighterHitbox` / `FighterHurtbox` y plantel funcional integrado (**Ryu, Ken, Chun-Li y Urien**).
* **Arenas 2.5D Multicapa:** Construcción de **Suzaku Castle (Japón)**, **Crowded Street (China)** y **Olympian Tomb (Grecia)** con desplazamiento `ParallaxBackground`, utilería animada y `FightHUD` con temporizador de 99 s.
* **Flujo Completo de Juego:** `MainMenu_Scene` navegable por teclado con submenús, pantalla de carga interactiva con minijuego de orbes (*Steering Behaviors*), `StoryMode_Scene` (prólogo narrativo + diálogos Ryu vs. Ken) y contrato `IFighterInput`.

### 4.2 Desarrollo de la Entrega Actual (Hitos Técnicos Alcanzados — Commit `5aec7211a`)
1. **Navegación por Waypoints 2.5D estilo *Hunter Assassin* (`minijuegowaypoint.unity` / `HunterAssassin.unity`):**
   * Laberinto táctico modular de `28 m × 22 m` a `128 PPU` exactos (bloques `1.0 m × 1.0 m` sin solapamiento ni deformación), sombras ambientales proyectadas y 3 salas interiores con tablones de madera.
   * Combinación de **circuitos de patrulla deterministas** (`WaypointCircuit.cs` en modos `Loop` y `PingPong` para **10 guardias autónomos**) con **navegación dinámica A\*** en 8 direcciones libre de GC (`TacticalPathfinder2D.cs`), trayectoria curva naranja con punta de flecha, fijación de guardias por clic, conos volumétricos de 72 rayos (`DynamicVisionCone2D.cs`), ráfagas de balas trazadoras bloqueables por cobertura (`HunterBullet2D.cs`) y gemas celestes magnéticas (`HunterVFXManager.cs`).
2. **Física Predictiva y Balística Parabólica (`NeonSiege.unity` / `SiegeBallistics.cs`):**
   * Demostración y corrección de la deriva vertical ($0.294\text{ m}$ a $T=3\text{ s}$) entre la fórmula parabólica continua y el integrador **Euler semi-implícito de Box2D** ($\Delta t = 0.02\text{ s}$).
   * Ecuación de compensación discreta exacta, predicción de blanco móvil oscilante $\mathbf{D}(t_0+T)$, validación de fase abierta de escudos periódicos y bisección de 14 iteraciones (**error `0.000 m`**, **96.3% de efectividad** en las 5 fases de campaña).
3. **Control Corporal con Azure Kinect DK y Sincronización de las 7 Poses Definidas:**
   * Promoción automática a GPU dedicada **NVIDIA RTX 3050** (`gpu_power_guard.py`, `~14 ms` en DirectML a `30.1 FPS`), cadena de filtrado `ConfidenceGate3D` + Mediana Condicional ($w=5$) + Filtro $1€$ y latencia extremo a extremo de **18.49 ms**.
   * Clasificador **Random Forest** entrenado con 14 sujetos (98 secuencias, 44 atributos geométricos invariantes a la velocidad): **95.92% ± 5.20%** en validación cruzada por sujeto (*GroupKFold*) y **100%** en poses sostenidas.
   * **Coincidencia 1 a 1 sin bucle continuo (`trigger_id`):** Sincronización exacta con las **7 poses definidas** (`idle`, `punch_right`, `punch_left`, `kick_right`, `kick_left`, `crouch`, `block`), disparando exactamente 1 animación por ataque sin repeticiones en bucle.

---

## 5. Planeación General del Proyecto (Cronograma de 6 Sprints — 36 Tareas)

La planificación abarca **12 semanas divididas en 6 Sprints quincenales**, con sesiones de integración presencial todos los martes en laboratorio rumbo a la sustentación final del **1 de diciembre de 2026**.

> **Nota sobre el estado actual (27 de octubre de 2026 — Sprint 4 activo):** Además de completar los Sprints 1–3 y los módulos de **Waypoints (FSM)** y **Física Predictiva (Neon Siege)**, el equipo adelantó e integró tareas clave de los Sprints 5 y 6 en el pipeline somatosensorial (como el `FightHUD` de 99 s y la cadena de filtrado matemático de ruido articular 3D).

### Resumen Ejecutivo de Sprints

| Sprint | Periodo | Sesiones de Laboratorio (Martes) | Objetivo Central del Sprint | Estado Global |
| :---: | :--- | :--- | :--- | :---: |
| **Sprint 1** | 07 Sep – 20 Sep 2026 | Mar 08 Sep · Mar 15 Sep | Cimientos 2D (100 PPU / 14 FPS), Ryu/Ken/Chun-Li, Arena Japón e `IFighterInput` + SDK Kinect. | ✅ Completado |
| **Sprint 2** | 21 Sep – 04 Oct 2026 | Mar 22 Sep · Mar 29 Sep | Colisionadores `Hitbox`/`Hurtbox`, motor de daño/bloqueo, VFX/Audio y clasificador inicial Kinect. | ✅ Completado |
| **Sprint 3** | 05 Oct – 18 Oct 2026 | Mar 06 Oct · Mar 13 Oct | Movimientos especiales, Arena China + Grecia, telemetría de combate y persistencia SQLite. | 🔄 Avanzado |
| **Sprint 4** | 19 Oct – 01 Nov 2026 | Mar 20 Oct · Mar 27 Oct | **Entrega Actual:** Waypoints FSM, Física Predictiva Balística, GPU RTX 3050 + 7 Poses Kinect 1:1 e inicio ML-Agents. | 🟢 Sprint Activo |
| **Sprint 5** | 02 Nov – 15 Nov 2026 | Mar 03 Nov · Mar 10 Nov | Entrenamiento RL (PPO) multi-dificultad, `AdaptiveAIManager`, selector de personajes, anunciador y guía visual Kinect. | ⏳ Próximo |
| **Sprint 6** | 16 Nov – 30 Nov 2026 | Mar 17 Nov · Mar 24 Nov | Balance competitivo de Frame Data, mezcla final de audio/shaders, estadísticas SQLite y build `.exe` a 60 FPS. | ⏳ Planificado |
| **Cierre** | **01 Dic 2026** | **Martes 01 de Diciembre** | **Sustentación y Demostración Oficial en Vivo con Sensor Azure Kinect DK.** | 🎯 Meta Final |

---

### Detalle de las 36 Tareas por Sprint y Responsable

#### Sprint 1 (07 Sep – 20 Sep 2026) — Cimientos de Animación, Escenario Base y Puente Kinect
| ID | Código | Responsable | Entregable / Tarea Técnica | Estado |
| :---: | :--- | :---: | :--- | :---: |
| 01 | `SP1-MARCO-01` | Marco | Máquina de estados base y física de locomoción/salto (`FighterAnimationTester` / `DuelFighter`). | ✅ Completado |
| 02 | `SP1-MARCO-02` | Marco | Pipeline de sprites y 64 `AnimationClips` a 14 FPS de **Ryu** (`02_Ryu`). | ✅ Completado |
| 03 | `SP1-SEBAS-03` | Sebas | Pipeline de sprites y secuencias a 14 FPS de **Ken** (`01_Ken` / `11_Ken`). | ✅ Completado |
| 04 | `SP1-SEBAS-04` | Sebas | Montaje del escenario **Suzaku Castle (Japón)** con `ParallaxBackground` y suelo físico $Y=0$. | ✅ Completado |
| 05 | `SP1-KEVIN-05` | Kevin | Pipeline de sprites y animaciones a 14 FPS de **Chun-Li** (`16_Chun_Li`). | ✅ Completado |
| 06 | `SP1-KEVIN-06` | Kevin | Contrato desacoplado `IFighterInput.cs`, `KeyboardFighterInput.cs` y puente Azure Kinect SDK. | ✅ Completado |

#### Sprint 2 (21 Sep – 04 Oct 2026) — Colisiones, Audio/VFX y Reconocimiento Postural
| ID | Código | Responsable | Entregable / Tarea Técnica | Estado |
| :---: | :--- | :---: | :--- | :---: |
| 07 | `SP2-MARCO-07` | Marco | Configuración de `FighterHitbox` y `FighterHurtbox` (cabeza, torso, piernas) de **Ryu**. | ✅ Completado |
| 08 | `SP2-MARCO-08` | Marco | Motor de combate 2D: cálculo de daño, retroceso, `Hitstun`, `Blockstun` y bloqueo frontal. | ✅ Completado |
| 09 | `SP2-SEBAS-09` | Sebas | Configuración de `FighterHitbox` y `FighterHurtbox` de **Ken**. | ✅ Completado |
| 10 | `SP2-SEBAS-10` | Sebas | Prefabs de efectos visuales e integración de música/voces en `SF3SoundManager.cs`. | ✅ Completado |
| 11 | `SP2-KEVIN-11` | Kevin | Configuración de `FighterHitbox` y `FighterHurtbox` de **Chun-Li**. | ✅ Completado |
| 12 | `SP2-KEVIN-12` | Kevin | Clasificador somatosensorial en Azure Kinect (detección de puñetazos y guardia en laboratorio). | ✅ Completado |

#### Sprint 3 (05 Oct – 18 Oct 2026) — Especiales, Nuevas Arenas y Persistencia de Datos
| ID | Código | Responsable | Entregable / Tarea Técnica | Estado |
| :---: | :--- | :---: | :--- | :---: |
| 13 | `SP3-MARCO-13` | Marco | Movimientos especiales de **Ryu** y prefab completo de **Urien** (`Fighter_Urien.prefab`). | ✅ Completado |
| 14 | `SP3-MARCO-14` | Marco | Grabador de telemetría de combates para entrenamiento (`MatchTelemetryLogger.cs`). | 🔄 En curso |
| 15 | `SP3-SEBAS-15` | Sebas | Movimientos especiales de **Ken** y duelo local completo en `JapanDuel.cs`. | ✅ Completado |
| 16 | `SP3-SEBAS-16` | Sebas | Escenarios **Crowded Street (China)** y **Olympian Tomb (Grecia)** con Parallax y props a 14 FPS. | ✅ Completado |
| 17 | `SP3-KEVIN-17` | Kevin | Movimientos especiales de **Chun-Li** (*Kikoken* y *Hyakuretsukyaku*). | 🔄 En curso |
| 18 | `SP3-KEVIN-18` | Kevin | Módulo de base de datos local SQLite (`DatabaseManager.cs`) para registro de partidas. | ⏳ Planificado |

#### Sprint 4 (19 Oct – 01 Nov 2026) — Waypoints, Física Predictiva, 7 Poses Kinect 1:1 e Imitación IA
| ID | Código | Responsable | Entregable / Tarea Técnica | Estado |
| :---: | :--- | :---: | :--- | :---: |
| — | `SP4-LAB-WP` | Equipo | **Módulo de Entrega:** Minijuego táctico **Waypoints (`Loop`/`PingPong`) + FSM de 4 estados** y shaders 2D. | ✅ Completado |
| — | `SP4-LAB-BAL` | Equipo | **Módulo de Entrega:** **Física Predictiva y Balística Discreta (`Neon Siege`)** libre de deriva Euler/Box2D. | ✅ Completado |
| 19 | `SP4-MARCO-19` | Marco | Configuración de entorno Unity ML-Agents y PyTorch CUDA para entrenamiento de agentes. | 🔄 En curso |
| 20 | `SP4-MARCO-20` | Marco | Entrenamiento inicial por imitación (*Behavioral Cloning* / GAIL) en GPU. | ⏳ Planificado |
| 21 | `SP4-SEBAS-21` | Sebas | *Super Arts* y efecto visual de destello cinemático (*Super Flash*) en combate. | 🔄 En curso |
| 22 | `SP4-SEBAS-22` | Sebas | Intros de duelo, poses de victoria y cinemáticas del Modo Historia (`StoryMode_Scene`). | ✅ Completado |
| 23 | `SP4-KEVIN-23` | Kevin | *Super Art* de **Chun-Li** (*Houyoku Sen* / *Senretsukyaku*). | ⏳ Planificado |
| 24 | `SP4-KEVIN-24` | Kevin | **Clasificador ML de las 7 Poses Definidas** (44 features estáticas, `95.92%` CV) y disparo único 1 a 1 en Unity. | ✅ Completado |

#### Sprint 5 (02 Nov – 15 Nov 2026) — IA Adaptativa RL, Flujo Arcade y Retroalimentación Visual
| ID | Código | Responsable | Entregable / Tarea Técnica | Estado |
| :---: | :--- | :---: | :--- | :---: |
| 25 | `SP5-MARCO-25` | Marco | Entrenamiento por refuerzo (PPO) en 3 niveles de dificultad (*Easy*, *Medium*, *Hard*). | ⏳ Planificado |
| 26 | `SP5-MARCO-26` | Marco | Gestor de dificultad dinámica adaptativa en tiempo real (`AdaptiveAIManager.cs`). | ⏳ Planificado |
| 27 | `SP5-SEBAS-27` | Sebas | Sistema de anunciador de rondas (*Round 1, Fight!, K.O.!*). | 🔄 En curso |
| 28 | `SP5-SEBAS-28` | Sebas | Menú de selección de personajes arcade con retratos e integración con arenas. | ⏳ Planificado |
| 29 | `SP5-KEVIN-29` | Kevin | HUD Arcade de combate con barras de salud, daño retardado y temporizador de 99 s (`FightHUD.cs`). | ✅ Completado (Adelantado) |
| 30 | `SP5-KEVIN-30` | Kevin | Guía visual en pantalla de telemetría/silueta somatosensorial de Azure Kinect. | 🔄 En curso |

#### Sprint 6 (16 Nov – 30 Nov 2026) — Pulido Competitivo, Filtrado Avanzado y Cierre
| ID | Código | Responsable | Entregable / Tarea Técnica | Estado |
| :---: | :--- | :---: | :--- | :---: |
| 31 | `SP6-MARCO-31` | Marco | Calibración final de latencia y balance competitivo de *Frame Data* del oponente IA. | ⏳ Planificado |
| 32 | `SP6-MARCO-32` | Marco | Auditoría de integración completa y compilación de ejecutable Standalone `.exe` estable a 60 FPS. | ⏳ Planificado |
| 33 | `SP6-SEBAS-33` | Sebas | Pulido visual de materiales/shaders y normalización de mezcla de audio BGM/SFX. | ⏳ Planificado |
| 34 | `SP6-SEBAS-34` | Sebas | Manual de usuario final y protocolo de demostración para sustentación. | ⏳ Planificado |
| 35 | `SP6-KEVIN-35` | Kevin | Cadena de filtrado de ruido articular 3D (`ConfidenceGate` + Mediana $w=5$ + Filtro $1€$) y guardia RTX 3050. | ✅ Completado (Adelantado) |
| 36 | `SP6-KEVIN-36` | Kevin | Pantalla de estadísticas post-combate alimentada por consultas SQLite. | ⏳ Planificado |

---

## 6. Metodología de Trabajo Colaborativo y Control de Versiones (Git)

* **Protección de Rama Principal (`main`):** Ningún integrante realiza *commits* directos sobre `main`. Todo desarrollo se encapsula en ramas de característica con convención `feature/sp<SPRINT>-<DEV>-<TAREA>` (por ejemplo, `feature/sp4-kevin-kinect-poses`).
* **Aislamiento de Prefabs y Escenas en Unity:** Cada integrante edita exclusivamente el *Prefab* de su luchador y valida en su escena *Sandbox* independiente (`Sandbox_Marco`, `Sandbox_Sebas`, `Sandbox_Kevin`, `Sandbox_China`, `Sandbox_Tomb`), evitando colisiones en archivos serializados YAML de Unity.
* **Trazabilidad Kanban y Sincronización Continua:** Los *Pull Requests* enlazan automáticamente su tarjeta con `Closes #<ISSUE>` y actualizan el registro compartido `Devs/Context/05_PROJECT_LIVE_STATUS.md` como fuente única de verdad del equipo.
