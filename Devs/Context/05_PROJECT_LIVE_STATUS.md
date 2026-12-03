# 📡 Estado Vivo y Changelog del Proyecto (Live Synchronization)
## KINECT STRIKE 2D (Unity + Azure Kinect + IA Adaptativa)

Este documento es la **fuente única de verdad en tiempo real** del proyecto. Cada vez que un desarrollador (Marco, Sebas o Kevin) y su asistente de IA completen una tarea, creen un nuevo script, refactoricen o eliminen algo, **DEBEN actualizar este archivo**.

Al hacer `git pull origin main`, todos los asistentes de IA leerán este documento para sincronizarse automáticamente con los avances del equipo.

---

### 📊 Resumen de Estado Actual del Proyecto (Sprint 1 Activo)

* **Sprint Activo:** Sprint 1 (Sep 7 – Sep 20, 2026)
* **Rama Principal:** `main`
* **Luchadores en Desarrollo:**
  - 👑 **Ryu (`02_Ryu` - Marco):** 64 AnimationClips sincronizados en `Ryu_Animator.controller`, probador interactivo de teclado `FighterAnimationTester.cs` listo.
  - 🔥 **Ken (`01_Ken` - Sebas):** Listo para organizar en 7 categorías y generar clips a 14 FPS.
  - ⚡ **Chun-Li (`03_ChunLi` - Kevin):** Listo para organizar en 7 categorías y generar clips a 14 FPS.

---

### 📝 Registro de Componentes y Scripts Creados

| Script / Asset | Ruta | Creado / Modificado Por | Propósito |
| :--- | :--- | :---: | :--- |
| `SF3AnimationBatchCreator.cs` | `Scripts/Editor/` | Marco | Generación de clips a 14 FPS y Auto-Populate del Animator en 1 clic. |
| `SF3AutoSpriteImporter.cs` | `Scripts/Editor/` | Marco | Importador automático con Point Filter, Uncompressed y BottomCenter. |
| `FighterAnimationTester.cs` | `Scripts/Testing/` | Marco | Probador de estados, ataques con retorno automático a idle y locomoción. |
| `FighterHurtbox.cs` | `Scripts/Combat/` | Marco | Componente de recepción de daño (cabeza, torso, piernas). |
| `FighterHitbox.cs` | `Scripts/Combat/` | Marco | Componente de ataque activo. |
| `FighterCombatColliders.cs` | `Scripts/Combat/` | Marco | Coordinador de activación/desactivación de hitboxes y voces. |
| `ParallaxBackground.cs` | `Scripts/Environment/` | Sebas / Marco | Scroll con efecto de profundidad 2.5D para escenarios. |
| `SF3JapanStageBuilder.cs` | `Scripts/Editor/` | Sebas | Generador del escenario Suzaku Castle (Japón) con Parallax y suelo físico Y=0. |
| `SF3ChinaStageBuilder.cs` | `Scripts/Editor/` | Sebas | Generador del escenario Crowded Street (China) con Parallax, límites de arena y props animados. |
| `AnimatedSpriteProp.cs` | `Scripts/Environment/` | Sebas | Controlador de props y espectadores vivos a 14 FPS para escenarios CPS-3. |
| `Stage_China.prefab` | `Prefabs/` | Sebas | Prefab oficial reutilizable del escenario de China con colisionadores y capas 2D. |
| `Sandbox_China.unity` | `Scenes/` | Sebas | Escena de combate independiente para duelos en el escenario de China con BGM oficial. |
| `IFighterInput.cs` | `Scripts/Input/` | Kevin | Interfaz desacoplada para desacoplar el origen de entrada (Teclado/Kinect/IA) del luchador. |
| `KeyboardFighterInput.cs` | `Scripts/Input/` | Kevin | Adaptador de teclado para locomoción, ataques normales y emulación de gestos. |
| `AzureKinectInput.cs` | `Scripts/Input/` | Kevin | Adaptador somatosensorial de Azure Kinect con cálculo cinemático de articulaciones 3D. |
| `AzureKinectBodyTracker.cs` | `Scripts/Input/` | Kevin | Conector del hardware Azure Kinect y Body Tracking SDK para Unity. |
| `KinectPoseMatcher.cs` | `Scripts/Input/` | Kevin | Comparador de poses calibradas en tiempo real desde JSON con cálculo de similitud (%). |
| `sf3_kinect_sagittal_visualizer.py` | `Tools/` | Kevin | Visualizador OpenCV con grabación dinámica de clips (35 frames), mini-video player en bucle, gestión de 10 sujetos y modo mockup (--mock). |
| `gesture_feature_extractor.py` | `Tools/` | Kevin | Extractor matemático de cinemática 3D: normalización local, ángulos relativos, velocidades instantáneas y 26 métricas agregadas por clip. |
| `train_gesture_classifier.py` | `Tools/` | Kevin | Entrenador de Random Forest con GroupKFold por sujeto, exportador ONNX a Unity Models y generador sintético. |
| `gesture_classifier.onnx` | `Assets/.../Models/` & `Tools/` | Kevin | Modelo tabular supervisado optimizado para inferencia en Unity Sentis / Python. |
| `clean_dataset_outliers.py` | `Tools/` | Kevin | Limpiador de outliers e interpolador de discontinuidades ToF con filtro 1€ adaptativo. |
| `test_live_gesture_classifier.py` | `Tools/` | Kevin | Testeador terminal interactivo de inferencia y auditor de sesgos/probabilidades por clase. |
| `test_live_kinect_classifier.py` | `Tools/` | Kevin | Detector somatosensorial en vivo con Azure Kinect físico y panel visual HUD de sesgos (7 clases). |
| `record_transition_graph.py` | `Tools/` | Kevin | Estudio de transiciones y combos con perspectiva DUAL (Frontal + Sagital), modo práctica libre, telemetría cinemática, creación ilimitada de nuevos sujetos en la UI y matriz 7x7 (42 aristas). |
| `DuelFighter.cs` | `Scripts/Combat/` | Sebas | Controlador de combate 2D con Rigidbody2D, orientación, animaciones, bloqueo frontal y hurtboxes (cabeza, torso, piernas). |
| `DuelRoster.cs` | `Scripts/Combat/` | Sebas | ScriptableObject que almacena 21 secuencias de sprites por personaje (230 Ken, 256 Ryu). |
| `JapanDuel.cs` | `Scripts/Combat/` | Sebas | Gestor del duelo local Ken vs. Ryu en Suzaku Castle (rondas, HUD de vida, KO y revancha). |
| `JapanDuelValidation.cs` | `Scripts/Editor/` | Sebas | Validador automatizado en Play Mode del duelo (`SF3 Tools > Validate Local Duel`). |
| `SF3JapanStageBuilder.cs` | `Scripts/Editor/` | Sebas | Constructor y ensamblador del escenario de Japón (Suzaku Castle) con parallax y colliders. |
| `StageParallaxTester.cs` | `Scripts/Testing/` | Sebas | Script de prueba de cámara para validar el desplazamiento de capas de parallax. |
| `SF3ChromaKeySprite.shader` | `Shaders/` | Sebas | Shader de ChromaKey para eliminación de fondos en sprites del escenario. |
| `ISteeringAgent.cs` | `Scripts/AI/Steering/` | Kevin | Contrato cinemático para entidades con aceleración de dirección (Reynolds). |
| `ISteeringBehavior.cs` | `Scripts/AI/Steering/` | Kevin | Contrato desacoplado para algoritmos de cálculo de fuerzas vectoriales de dirección. |
| `SeekBehavior.cs` | `Scripts/AI/Steering/` | Kevin | Algoritmo clásico de Persecución (Seeking) de Craig Reynolds con frenado suave de llegada. |
| `WanderBehavior.cs` | `Scripts/AI/Steering/` | Kevin | Algoritmo clásico de Merodeo (Wandering) de Craig Reynolds con círculo virtual y variación angular. |
| `SteeringUIEntity.cs` | `Scripts/AI/Steering/` | Kevin | MonoBehaviour cinemático para mover entidades en Canvas UI con rebote elástico perimetral. |
| `MainMenuController.cs` | `Scripts/UI/` | Kevin | Menú principal interactivo 100% navegable con teclado, submenú Versus (Bot / 2P) y SFX arcade. |
| `LoadingScreenController.cs` | `Scripts/UI/` | Kevin | Controlador de pantalla de carga asíncrona, barra de progreso y orquestador del minijuego. |
| `LoadingMinigameManager.cs` | `Scripts/UI/` | Kevin | Administrador del minijuego estilo DBZ Tenkaichi 3 que coordina orbes Wandering y buscador Seeking. |
| `MiniFighterController.cs` | `Scripts/UI/` | Kevin | Avatar 2D jugable en la pantalla de carga (movimiento horizontal, salto, golpe y animación de Ryu). |
| `FightHUD.cs` | `Scripts/UI/` | Marco / Sebas | HUD de combate arcade (barras de vida P1/P2 con daño retardado y contador central de 99s). |
| `TenkaichiDialogueManager.cs` | `Scripts/UI/` | Marco / Kevin | Sistema de cinemáticas y diálogos estilo DBZ Budokai Tenkaichi 3 con lore original de KINET STRIKE y selector de episodios. |
| `Stage_Tomb.prefab` | `Prefabs/` | Sebas / Marco | Prefab oficial del escenario Tumba Olímpica (Grecia) con columnas de mármol y BGM de Urien. |
| `Fighter_Urien.prefab` | `Prefabs/` | Marco | Prefab de Urien con Animator CPS-3 a 14 FPS, Aegis Reflector, Chariot Rush y Super Art. |
| `Sandbox_Tomb.unity` | `Scenes/` | Sebas / Marco | Escena de combate versus en la Tumba Olímpica de Urien con HUD y música oficial. |
| `StoryMode_Scene.unity` | `Scenes/` | Marco / Kevin | Escena del Modo Historia con cinemáticas y diálogos estilo DBZ Budokai Tenkaichi 3. |
| `SF3MainMenuBuilder.cs` | `Scripts/Editor/` | Kevin | Generador automatizado de la escena `MainMenu_Scene.unity` y sincronizador de `EditorBuildSettings`. |
| `SF3SoundManager.cs` | `Scripts/Audio/` | Marco / Sebas | Singleton para reproducir BGM, SFX y voces de luchadores. |
| `IStealthAlertListener.cs` | `Scripts/AI/` | Equipo | Contrato desacoplado para receptores de disturbios y alertas acústicas de sigilo. |
| `IStealthAlertSystem.cs` | `Scripts/AI/` | Equipo | Contrato para emisión y registro de perturbaciones sonoras. |
| `StealthAlertManager.cs` | `Scripts/AI/` | Equipo | Coordinador reactivo de perturbaciones acústicas en el nivel. |
| `IVisionCone.cs` | `Scripts/AI/` | Equipo | Contrato desacoplado para conos de visión procedurales 2D con oclusión por Raycast. |
| `DynamicVisionCone2D.cs` | `Scripts/AI/` | Equipo | Cono de visión dinámico 2D en abanico procedural (FOV 72°, 36 rayos, oclusión por muros y colores de alerta). |
| `IHunterTarget.cs` | `Scripts/AI/` | Equipo | Contrato para objetivos eliminables, derribos sigilosos y daño en combate. |
| `HunterGuardNPC.cs` | `Scripts/AI/` | Equipo | Guardia táctico con linterna ToF/Raycast, FSM (patrulla, barrido angular, sospecha, disparo y muerte) e indicadores de alerta. |
| `StealthCollectible.cs` | `Scripts/AI/` | Equipo | Orbes coleccionables con efectos luminosos para el minijuego de waypoints. |
| `StealthGoal.cs` | `Scripts/AI/` | Equipo | Portal Rinnegan dimensional de extracción con shader custom y detección de victoria. |
| `StealthMinigameManager.cs` | `Scripts/AI/` | Equipo | Gestor del minijuego de sigilo por waypoints, contador de orbes y HUD retro. |
| `StealthPlayerController.cs` | `Scripts/AI/` | Equipo | Controlador de Ryu con movimiento suave, colisiones sólidas y físicas 2D en minijuego de sigilo. |
| `WaypointCircuit.cs` | `Scripts/AI/` | Equipo | Circuito de waypoints para patrullaje con gizmos y bucles de nodos. |
| `WaypointPatrolNPC.cs` | `Scripts/AI/` | Equipo | Centinelas y patrulleros que recorren waypoints con detección perimétrica de Ryu. |
| `WaypointMinigameBuilder.cs` | `Scripts/Editor/` | Equipo | Generador y ensamblador de la escena minijuegowaypoint con pilares, orbes y portal. |
| `RinneganPortal2D.shader` | `Shaders/` | Equipo | Shader procedural de vórtice dimensional Rinnegan para el portal del minijuego. |
| `RockStone2D.shader` | `Shaders/` | Equipo | Shader procedural para pilares de roca del minijuego. |
| `minijuegowaypoint.unity` | `Scenes/` | Equipo | Escena jugable del minijuego de sigilo y waypoints. |
| `SpriteFrameAnimator.cs` | `Scripts/Loading/` | Marco / Equipo | Reproductor ligero de secuencias de frames a 14 FPS CPS-3 sin allocations de GC. |
| `StoryPrologueController.cs` | `Scripts/UI/` | Marco / Kevin | Prólogo narrativo en pantalla negra del Modo Historia explicando el porqué de la pelea Ryu vs Ken. |
| `SF3StoryModeBuilder.cs` | `Scripts/Editor/` | Marco / Kevin | Constructor automatizado de la escena StoryMode_Scene con estética CPS-3 y Canvas UI. |
| `NeonSiegeGame.cs` | `Minigames/NeonSiege/` | Equipo | Controlador principal del minijuego de campaña balística de proyectiles con Ryu contra Urien. |
| `NeonSiege.unity` | `Minigames/NeonSiege/` | Equipo | Escena jugable de Neon Siege en azoteas de Hong Kong. |
| `KinectUDPReceiver.cs` | `Scripts/Input/` | Kevin | Receptor UDP no bloqueante y thread-safe (puerto 5005) para telemetría somatosensorial en tiempo real (`seq`, GPU/IR, `pelvis_x/y`, `torso_lean_x`, `shoulder_tilt` e `is_crouching`). |
| `KinectFighterInput.cs` | `Scripts/Input/` | Kevin | Adaptador somatosensorial de IFighterInput con locomoción por inclinación lateral de hombros/cabeza (`ShoulderHeadTilt` por defecto), salto por altura+velocidad de pelvis, golpes agachado (`is_crouching`), Auto-Spacing opcional y teclado fallback en paralelo. |
| `KinectBridgeLauncher.cs` | `Scripts/Input/` | Kevin | Lanzador automático `DontDestroyOnLoad` de `StreamingAssets/KinectBridge/KinectBridge.exe` al arrancar el juego (con reconexión `[F6]` y cierre sincronizado por `--parent-pid`). |
| `kinect_bridge_service.py` | `Tools/` | Kevin | Servicio headless Azure Kinect + Random Forest en NumPy puro (`gesture_forest.npz`), telemetría 3D (`shoulder_tilt`, `is_crouching`, ataques agachado) y watchdog de proceso padre. |
| `build_kinect_bridge.py` | `Tools/` | Kevin | Empaquetador PyInstaller liviano (`--onedir --noconsole`) que exporta `gesture_forest.npz` y copia las DLLs nativas de Azure Kinect / DirectML en `Assets/StreamingAssets/KinectBridge/`. |
| `IKinectJointFilter.cs` | `Scripts/Input/KinectFilters/` | Kevin | Contrato desacoplado Zero-GC para cadenas de filtrado espacial-temporal de articulaciones 3D en C#. |
| `KinectJointFilterChain.cs` | `Scripts/Input/KinectFilters/` | Kevin | Cadena de filtrado 3D para 32 joints (Mediana Temporal Condicional $w=5$ + Filtro $1€$ / Holt Doble Exponencial) sin allocations por frame. |
| `gpu_power_guard.py` | `Tools/kinect_stabilizer/` | Kevin | Forzado automático de dGPU NVIDIA RTX 3050 (`GpuPreference=2;` en HKCU + `SHIM_MCCOMPAT` + enumeración DXGI `0x10DE`) incluso en ahorro de batería. |
| `tracker_configurator.py` | `Tools/kinect_stabilizer/` | Kevin | Inicializador seguro de `k4abt_tracker_configuration_t` (TensorRT/CUDA/DirectML, `temporal_smoothing=0.0`, modelo Lite y sync Master/Subordinate 3.5 mm). |
| `joint_filters.py` | `Tools/kinect_stabilizer/` | Kevin | Filtros matemáticos vectorizados: `ConfidenceGate3D`, `ConditionalTemporalMedian3D`, `StatefulOneEuroFilter3D` (paridad con entrenamiento ML) y `HoltDoubleExponentialFilter3D`. |
| `floor_estimator.py` | `Tools/kinect_stabilizer/` | Kevin | Estimador de plano de suelo mediante extrínsecos IMU->Depth (inclinación 6° NFOV) + RANSAC guiado por gravedad y clamp plantar de tobillos. |
| `environment_ir_check.py` | `Tools/kinect_stabilizer/` | Kevin | Auditor en tiempo real de saturación IR solar/especular (`>=60000 ADU`), huecos ToF y rango operativo `0.5 - 3.5 m`. |
| `body_selector.py` | `Tools/kinect_stabilizer/` | Kevin | Selector persistente de `body_id` con histéresis en `[0.5, 3.5] m` y extracción completa de posición, orientación y `confidence_level`. |
| `async_pipeline.py` | `Tools/kinect_stabilizer/` | Kevin | Productor asíncrono no bloqueante (`latest-wins`) que desacopla captura/inferencia Kinect del renderizado y red UDP. |
| `check_maintenance.py` | `Tools/kinect_stabilizer/` | Kevin | Verificador automatizado de versiones SDK (`k4a.dll`, `k4abt.dll`, `directml.dll`, CUDA/cuDNN, modelos ONNX) y estado de la RTX 3050. |
| `test_joint_filters.py` | `Tools/tests/` | Kevin | Suite de pruebas unitarias de paridad 1€ con entrenamiento, rechazo de picos ToF sin lag en golpes rápidos, selector de cuerpo y clamp de suelo. |
| `16_OPTIMIZACION_PIPELINE_AZURE_KINECT_TOF_GPU_FILTROS.md` | `Docs/Manuales_Junior_Devs/` | Kevin | Guía técnica integral del pipeline Azure Kinect: protocolo ToF/IR, configuración C++/Python/C#, forzado de dGPU, sync Jack 3.5 mm y matemática de filtros. |
| `generate_presentation_pptx.py` | `Tools/` | Equipo | Generador automatizado de la presentación institucional PowerPoint (`.pptx`) de 9 diapositivas (Carátula UNSA, Índice, 1.ª Entrega, Waypoints FSM, Física Predictiva Euler/Box2D, Azure Kinect + 7 Poses ML, Trabajo por Terminar y Cierre). |
| `Presentacion_Avance_KINECT_STRIKE_2D.pptx` | `Docs/` | Equipo | Presentación oficial editable en PowerPoint sincronizada con la copia del Escritorio. |
| `PROYECTO_Y_PLANEACION_KINECT_STRIKE_2D.md` | `Docs/` | Equipo | Documento consolidado con ficha institucional, arquitectura técnica, avances por entrega y planeación maestra de los 6 Sprints (36 tareas). |
| `ITacticalPathfinder.cs` | `Minigames/HunterAssassin/Scripts/` | Equipo | Contrato desacoplado para cálculo de rutas de waypoints A* en 2D. |
| `CharacterColliderRegistry.cs` | `Minigames/HunterAssassin/Scripts/` | Equipo | Registro O(1) Zero-GC de colisionadores de personajes para excluirlos en Raycasts de linternas y A*. |
| `TacticalPathfinder2D.cs` | `Minigames/HunterAssassin/Scripts/` | Equipo | Motor A* de 8 direcciones libre de GC con String-Pulling y redondeo Chaikin para rutas curvas naranjas. |
| `HunterVFXManager.cs` | `Minigames/HunterAssassin/Scripts/` | Equipo | Gestor de efectos viscerales Hunter Assassin (sangre en suelo, anillos de corte, gemas magnéticas y chispas). |
| `HunterBullet2D.cs` | `Minigames/HunterAssassin/Scripts/` | Equipo | Proyectil trazador balístico de guardias bloqueable físicamente por pilares, cajas y muros. |
| `HunterPlayerController.cs` | `Minigames/HunterAssassin/Scripts/` | Equipo | Controlador cenital de Ryu con ruta A* curva + flecha naranja, fijación de guardia por clic, WASD, teclas de ataque y barra flotante de 1000 HP. |
| `HunterAssassinManager.cs` | `Minigames/HunterAssassin/Scripts/` | Equipo | Orquestador de nivel único autocontenido (0/10 objetivos, gemas recolectadas, cronómetro y cartel de resultado). |
| `HunterAssassinBuilder.cs` | `Minigames/HunterAssassin/Editor/` | Equipo | Constructor del laberinto modular 2.5D de 28x22 m a 128 PPU exactos con sombras proyectadas, salas de madera y 10 guardias. |

---

### ⚠️ Elementos Obsoletos / Deprecados (NO USAR)

* ❌ **Flechas con `Has Exit Time` en Mecanim:** Prohibido usar transiciones con flechas para ataques. Usar siempre `animator.Play(clipName, 0, 0f)`.
* ❌ **Recortar PNGs a mano (*Tight Crop*):** Prohibido alterar las dimensiones originales de los lienzos arcade.
* ❌ **Pivotes en el centro (*Center*):** Todos los sprites deben usar `BottomCenter` ($X=0.5, Y=0$) o Custom Pivot documentado.

---

### 🔄 Historial de Cambios Recientes (Changelog)

* **2026-12-02 (Release v2.0.0 — Modo Historia Torre MK3 "Choose Your Destiny" con 6 Escenarios/Rivales, Sonidos de Combate e IA Justa para Kinect):**
  - **Sonidos Oficiales de Combate y Voces (`DuelFighter.cs`, `Resources/Audio/Combat/`):** Integrados 46 clips `.wav` auténticos de SF3 (swings ligeros/pesados, impactos de puño/patada, bloqueos, salto/aterrizaje, KO y voces propias de Ryu, Ken, Chun-Li, Alex, Ibuki, Urien y Akuma) en dos canales `AudioSource` independientes.
  - **Torre del Modo Historia estilo Ultimate Mortal Kombat 3 (`StoryCampaignProgress.cs`, `StoryPrologueController.cs`):** Minijuegos retirados del Modo Historia (quedan solo en el submenú Minijuegos). Nueva pantalla **`CHOOSE YOUR DESTINY`** con portal púrpura y 4 torres de piedra ascendentes (`NOVICE` 3, `WARRIOR` 4, `MASTER` 5, `GRAND MASTER` 6) + ascenso animado de Ryu bloque a bloque al derrotar a cada rival.
  - **6 Escenarios y 6 Oponentes Completos (`DuelRoster.cs`, `JapanDuel.cs`, `StoryTowerRosterBuilder.cs`):** `Sandbox_Sebas` (Ken), `Sandbox_China` (Chun-Li), `Sandbox_USA` (Alex), `Sandbox_Ibuki` (Ibuki), `Sandbox_Tomb` (Urien) y `Sandbox_Akuma` (Akuma Jefe Final), con `crouch_idle` recortado sin bucle, BGM y retratos propios, todos registrados en `EditorBuildSettings`.
  - **IA Rebalanceada al Ritmo de Unity + Kinect (`StoryEnemyAIInput.cs`):** Eliminado el input-reading de bloqueo (~90%) y el spam de 0.28s; ahora mantiene topes justos y ganables por dificultad (`0.58s` a `0.35s` de reacción, bloqueo máx. `24%`–`42%`).

* **2026-12-02 (Puente Kinect Automático Embebido, Calibración Pre-Combate, Caminata Hombros/Cabeza, Golpes Agachado y Fix AR):**
  - **Auto-arranque de Azure Kinect sin terminal externa (`KinectBridgeLauncher.cs`, `Tools/kinect_bridge_service.py`, `Tools/build_kinect_bridge.py`):** El juego lanza automáticamente `StreamingAssets/KinectBridge/KinectBridge.exe` (Random Forest puro en NumPy `gesture_forest.npz` con paridad exacta `2.86e-08` y DirectML GPU), se auto-cierra al salir de Unity vía `--parent-pid`, y permite reconectar con `[F6]`.
  - **Caminata Estable por Hombros/Cabeza (`shoulder_tilt`) y Salto Mejorado (`KinectFighterInput.cs`, `KinectUDPReceiver.cs`):** Modo `ShoulderHeadTilt` como locomoción por defecto (con histéresis y sin ruido de pelvis), más salto dual (altura o impulso vertical sincronizado por `seq`) que no es bloqueado por la flexión natural previa al salto.
  - **Transición Pre-Combate de Posicionamiento y Confirmación por Pose (`JapanDuel.cs`):** Gate de 2 pasos antes del combate cuando Kinect está conectado: Paso 1 fija centro/altura/inclinación en zona verde (`Z: 1.45-2.85 m`, `1.0 s`) y Paso 2 exige confirmar con una pose de combate (`block` o ataque); incluye `RECALIBRAR KINECT` en el menú de Pausa y salto manual con `[ESPACIO/ENTER]`.
  - **Fix de Bucle en Crouch y Ataques Agachado (`DuelFighter.cs`, `Tools/gesture_feature_extractor.py`, `KinectFighterInput.cs`):** Corregido el loop de `crouch_idle` (reproduce bajada `0..1` una sola vez y mantiene guardia en `2..8` sin volver a pararse), añadido `detect_crouch_attack_override` (0/14 falsos positivos en dataset) y bandera `is_crouching` para ejecutar `crouch_light/heavy_punch` y `crouch_light/heavy_kick` desde postura agachada.
  - **Fix de Pantalla Negra en Modo Espejo AR (`ARCameraMirrorBackground.cs`):** Filtra cámaras virtuales (`EShare Virtual Camera`, `OBS`, etc.), prioriza cámaras físicas reales, añade `[F9]` para rotar cámaras en vivo y corrige capa de fondo (`Background_Sky`).

* **2026-11-30 (Locomoción Cinemática 3D y Salto Somatosensorial con Azure Kinect):**
  - **Telemetría Cinemática 3D en UDP (`Tools/test_live_kinect_classifier.py` & `KinectUDPReceiver.cs`):** Añadidos los campos `pelvis_x`, `pelvis_y` y `torso_lean_x` al datagrama UDP JSON y al struct `KinectGesturePacket` (con propiedades `PelvisX`, `PelvisY`, `TorsoLeanX`).
  - **Caminar y Saltar con el Cuerpo (`KinectFighterInput.cs`):** Implementada locomoción lateral configurable (`KinectLocomotionMode`: `LateralStep`, `TorsoLean`, `Disabled`) con autocalibración de centro en warmup, detección de salto por elevación de pelvis con cooldown anti-rebote tras agacharse, atajos en vivo (`[F3]` recalibrar centro, `[F4]` alternar modo, `[F5]` invertir eje X) y actualización del HUD de telemetría.

* **2026-11-02 (Reconstrucción Fiel al Video de Referencia de 'Hunter Assassin' — Navegación A* por Waypoints, Laberinto Modular 28x22 y Efectos Viscerales):**
  - **Navegación Táctica A* con Ruta Curva Naranja y Fijación de Objetivos (`TacticalPathfinder2D.cs`, `HunterPlayerController.cs`):** Al hacer clic en cualquier punto del suelo, Ryu traza una ruta curva naranja con punta de flecha triangular que rodea automáticamente muros, cajas y pilares sin atascarse; al hacer clic directamente sobre un guardia, aparece un anillo táctico pulsante bajo él y Ryu actualiza su ruta A* dinámicamente hasta emboscarlo. Conserva controles híbridos `WASD` y teclas de ataque manual (`[Espacio]`, `[E]`, `[J]`, `[Clic Der]`) más corte automático a quemarropa y barra flotante horizontal de `1000 HP`.
  - **Laberinto Modular 2.5D de 28x22 m sin Superposiciones (`HunterAssassinBuilder.cs`, `generate_hunter_assassin_sprites.py`):** Todos los bloques (`wall_concrete_topdown`, `crate_wood`, `crate_metal_green`, `pillar_cover`) importados a `128 PPU` (`1.0m x 1.0m` exacto sin escalado deformado), con sombras ambientales proyectadas (`shadow_drop.png`), losas de concreto industrial y 3 salas interiores con tablones de madera (`floor_wood.png`).
  - **IA de 10 Guardias con Linternas de 72 Rayos y Balas Trazadoras Reales (`HunterGuardNPC.cs`, `DynamicVisionCone2D.cs`, `HunterBullet2D.cs`):** 10 guardias distribuidos en circuitos despejados; conos de luz que proyectan sombras nítidas tras pilares/cajas, ráfagas de balas físicas bloqueables por cobertura y persecución/retorno al circuito mediante A* cuando Ryu se esconde o genera ruido.
  - **Juice Visual Hunter Assassin y Nivel Único Autocontenido (`HunterVFXManager.cs`, `HunterAssassinManager.cs`):** Manchas de sangre persistentes, ondas expansivas naranjas de corte, explosión radial de 12 gemas celestes con atracción magnética hacia Ryu (`+12`), contador de gemas y cartel de victoria inmediata al eliminar `10/10` guardias.

* **2026-11-02 (Perspectiva Cenital Pura 2D Top-Down Idéntica a Hunter Assassin):**
  - **Transformación Visual a Vista Superior Completa (Top-Down):** Generado catálogo completo de sprites cenitales con Pillow ([`generate_hunter_assassin_sprites.py`](file:///C:/Users/USUARIO/Desktop/ProyectDSJ\SF3-Kinect-Strike/Tools/generate_hunter_assassin_sprites.py)) en `Assets/.../HunterAssassin/Sprites/`:
    - **Ryu Cazador Top-Down:** Vista superior de hombros, torso de Gi blanco, cinturón, puños de combate y cinta roja con nudo ondeando hacia atrás. Rotación suave de 360° orientada a la dirección de movimiento.
    - **Guardias Soldados Top-Down:** Uniforme azul táctico, hombreras, boina roja inclinada y fusil táctico extendido hacia adelante con linterna frontal acoplada a la boca del cañón.
    - **Cajas de Madera con Aspa 'X':** Textura exacta a la captura de Hunter Assassin (madera ámbar, marco exterior oscuro y tablones cruzados en X con remaches).
    - **Contenedores de Camuflaje Verde y Muros de Hormigón Biselados:** Bloques en 'L' y muros divisores con bisel oscuro y superficie de hormigón.
    - **Mosaico de Pavimento de Almacén:** Suelo embaldosado de hormigón con juntas de dilatación.
  - **Línea de Trayectoria Táctica Naranja (Touch Path):** Indicador de ruta con `LineRenderer` de gradiente naranja-amarillo al hacer clic o tap en el suelo para rodear esquinas, idéntico a la flecha curva de Hunter Assassin.
  - **HUD de Blancos Superior Izquierdo:** Icono de punto de mira verde táctico 🎯 (`ui_crosshair.png`) con contador bold `X / 4` (como el `2/10` de la foto de referencia).
  - **Rotación 360° y Disparo en Boca de Cañón ([`HunterGuardNPC.cs`](file:///C:/Users/USUARIO/Desktop/ProyectDSJ/SF3-Kinect-Strike/Assets/StreetFighter3_ThirdStrike/Scripts/AI/HunterGuardNPC.cs)):** Todos los guardias rotan en 360° hacia sus waypoints, ejecutan barridos angulares suaves de linterna y proyectan el cono de luz directamente desde la boca del fusil.
  - **Ensamblado Cenital en Vivo:** Escena regenerada automáticamente en el Editor de Unity mediante flag `Temp/rebuild_waypoints.flag` con 4 guardias, muros en 'L', cajas de cobertura y portal de extracción Rinnegan.

* **2026-11-02 (Rediseño Táctico del Minijuego de Waypoints a Experiencia 'Hunter Assassin'):**
  - **Cono de Visión Dinámico 2D ([`DynamicVisionCone2D.cs`](file:///C:/Users/USUARIO/Desktop/ProyectDSJ/SF3-Kinect-Strike/Assets/StreetFighter3_ThirdStrike/Scripts/AI/DynamicVisionCone2D.cs)):** Generador procedural de malla en abanico (72° de apertura, 36 rayos, radio de 4.8 m) con oclusión real por `Physics2D.Raycast` contra muros/obstáculos. Soporta transiciones de color y estado de alerta: 🟡 Patrulla (amarillo linterna), 🟠 Sospecha (naranja) y 🔴 Alerta/Combate (rojo intenso).
  - **Guardias FSM con Waypoints e Inteligencia Sónica ([`HunterGuardNPC.cs`](file:///C:/Users/USUARIO/Desktop/ProyectDSJ/SF3-Kinect-Strike/Assets/StreetFighter3_ThirdStrike/Scripts/AI/HunterGuardNPC.cs)):** Máquina de estados con patrullaje por waypoints, barrido angular suave de linterna en esquinas ($\pm 35^\circ$), respuesta a disturbios sónicos ([`StealthAlertManager.cs`](file:///C:/Users/USUARIO/Desktop/ProyectDSJ/SF3-Kinect-Strike/Assets/StreetFighter3_ThirdStrike/Scripts/AI/StealthAlertManager.cs)), persecución armada/disparos al detectar a Ryu y desvanecimiento al ser asesinados. Incluye badges visuales de alerta (`!` y `?`).
  - **Cazador Ryu con Sigilo y Derribos Furtivos ([`StealthPlayerController.cs`](file:///C:/Users/USUARIO/Desktop/ProyectDSJ/SF3-Kinect-Strike/Assets/StreetFighter3_ThirdStrike/Scripts/AI/StealthPlayerController.cs)):** Controles duales (Clic/Touch estilo Hunter Assassin + Teclado WASD), sistema de 100 HP, ejecución automática de takedowns instantáneos con sprites de golpe fuerte (`heavy_punch_close`) al aproximarse fuera del cono de visión, y retroalimentación de daño con parpadeo rojo.
  - **Distribución de Escenario Complejo Táctico ([`WaypointMinigameBuilder.cs`](file:///C:/Users/USUARIO/Desktop/ProyectDSJ/SF3-Kinect-Strike/Assets/StreetFighter3_ThirdStrike/Scripts/Editor/WaypointMinigameBuilder.cs)):** Ensamblado automatizado con 3 circuitos de waypoints para 3 objetivos (Ken en pasillo Norte, Sean en cruce central y Dudley en bóveda Este), paredes divisorias estratégicas, pilares de cobertura, portal Rinnegan bloqueado hasta eliminar a los 3 guardias y HUD Arcade con conteo de objetivos, vida y temporizador.

* **2026-10-27 (Presentación PowerPoint Institucional `.pptx` de Avance de Proyecto):**
  - Creado el generador `Tools/generate_presentation_pptx.py` y exportada la presentación editable `Presentacion_Avance_KINECT_STRIKE_2D.pptx` directamente en el Escritorio del usuario (con copia sincronizada en `Docs/Presentacion_Avance_KINECT_STRIKE_2D.pptx`), diseñada en paleta limpia institucional UNSA (blanco editorial `#FFFFFF`, azul marino `#0F2942` y granate `#991B1B`) con las 7 diapositivas requeridas y los sprites pixel-perfect de las 7 poses activas.

* **2026-10-27 (Presentación Web Interactiva de Avance en HTML5):**
  - Creada la presentación tipo aplicación web en `Docs/Presentacion_Avance/index.html` junto con sus capturas y sprites en `Docs/Presentacion_Avance/img/`, estructurada en 7 diapositivas (Carátula con integrantes UNSA, Índice interactivo, Resumen de la 1.ª Entrega, Waypoints + Simulador FSM en vivo, Física Predictiva + Laboratorio Euler vs. Continuo, Pipeline Azure Kinect GPU RTX 3050 y Clasificador ML de las 7 Poses Definidas).

* **2026-10-27 (Unificación de Identidad Visual a `KINECT STRIKE 2D`):**
  - Reemplazadas todas las ocurrencias visibles en escenas Unity (`StoryMode_Scene.unity`, `MainMenu_Scene.unity`), `ProjectSettings.asset` (`productName: KINECT STRIKE 2D`), constructores de escenas (`SF3MainMenuBuilder.cs`, `SF3StoryModeBuilder.cs`), HUDs y diálogos (`SiegeArcadeHUD.cs`, `TenkaichiDialogueManager.cs`, `KinectFighterInput.cs`, `AzureKinectInput.cs`, `KinectPoseMatcher.cs`), herramientas Python (`test_live_kinect_classifier.py`, visualizadores y scripts) y documentación del proyecto de `"Street Fighter III"` / `"STREET FIGHTER III: 3rd STRIKE"` a **`"KINECT STRIKE 2D"`**, preservando intactas las rutas `Assets/StreetFighter3_ThirdStrike/...` y los namespaces C# `StreetFighter3.*`.

* **2026-10-27 (Disparo Único en las 7 Poses Definidas — Eliminación de Bucle Continuo):**
  - **Clasificador en Vivo (`Tools/test_live_kinect_classifier.py`) y Receptor UDP (`KinectUDPReceiver.cs`):** Eliminado el cronómetro de retención continua de `0.5 s` y la repetición en bucle; ahora confirma las **7 poses definidas** (`idle`, `punch_left`, `punch_right`, `kick_left`, `kick_right`, `crouch`, `block`) en ~2 ticks (`~100 ms`) e incrementa un `trigger_id` de disparo único por cada ataque.
  - **Adaptadores de Luchador en Unity (`KinectFighterInput.cs` & `FighterAnimationTester.cs`):** Cada pose de ataque (`punch_left`, `punch_right`, `kick_left`, `kick_right`) reproduce su animación **exactamente 1 vez** (`ConsumeSingleAttackIfMatching` / `TryConsumeKinectAttack`) sin repetir mientras mantengas el brazo o pierna extendidos; para lanzar otro golpe basta con volver a `idle` o cambiar de pose. Conectado tanto en `DuelFighter.cs` (`Sandbox_Sebas`) como en `FighterAnimationTester.cs` (`Sandbox_China`).

* **2026-10-27 (Optimización Integral del Pipeline Azure Kinect + Forzado Automático de RTX 3050 + Filtrado Matemático 3D):**
  - **Forzado Automático de dGPU en Ahorro de Batería (`gpu_power_guard.py` & `AzureKinectBodyTracker.cs`):** Registro automático en `HKCU\Software\Microsoft\DirectX\UserGpuPreferences` (`GpuPreference=2;` sin permisos de administrador) para `python.exe` y el ejecutable/Editor de Unity, activación de `SHIM_MCCOMPAT=0x800000001`, enumeración nativa `IDXGIFactory1::EnumAdapters1` priorizando `VendorId == 0x10DE` (NVIDIA GeForce RTX 3050 Laptop 4 GB) y alerta de modo Eco de hardware.
  - **Configuración Óptima del SDK y Sincronización (`tracker_configurator.py`):** Precarga explícita de DLLs (`directml.dll`, `onnxruntime.dll`, `k4abt.dll`), cascada automática de backends GPU (`TensorRT -> CUDA -> DirectML -> CPU`) sobre el índice DXGI de la RTX 3050, desactivación del suavizado interno del SDK (`temporal_smoothing = 0.0`), soporte de `dnn_model_2_0_lite_op11.onnx` y configuración Master/Subordinate por Jack 3.5 mm (`>= 160 µs` de desfase óptico ToF).
  - **Filtrado Matemático Sin Doble Suavizado (`joint_filters.py` & `KinectJointFilterChain.cs`):** Implementados `ConfidenceGate3D`, `ConditionalTemporalMedian3D` ($w=5$ condicionada por umbral Hampel/MAD para 0 ms de retardo en puñetazos/patadas reales), `StatefulOneEuroFilter3D` (`min_cutoff=1.0, beta=0.007, d_cutoff=1.0`, paridad exacta con `gesture_feature_extractor.py`) y `HoltDoubleExponentialFilter3D`. En `test_live_kinect_classifier.py`, el extractor recibe `apply_filter=False` cuando la cadena en vivo está activa.
  - **Estabilización de Suelo y Auditoría ToF/IR (`floor_estimator.py`, `environment_ir_check.py`, `body_selector.py`, `async_pipeline.py`):** Detección del plano de suelo transformando el acelerómetro IMU al marco Depth (`6°` de inclinación NFOV) + RANSAC y clamp plantar de tobillos/pies; bloqueo persistente de `body_id` en `[0.5, 3.5] m`; hilo productor asíncrono `latest-wins` y telemetría extendida en `KinectUDPReceiver.cs` (`seq`, `tracker_ms`, `backend`, `ir_status`).
  - **Verificación y Documentación (`check_maintenance.py`, `test_joint_filters.py`, Manual `16_*.md`):** Auditor de dependencias SDK/GPU, 6 pruebas unitarias automatizadas aprobadas y guía técnica modular en `Docs/Manuales_Junior_Devs/`.

* **2026-10-20 (Conexión Somatosensorial Kinect + ML al Modo Historia Ryu vs Ken):**
  - **Transmisor UDP en Python (`Tools/test_live_kinect_classifier.py`):** Integrado canal de transmisión de datagramas UDP JSON de baja latencia (<3ms) a 30 FPS hacia Unity (`127.0.0.1:5005`), compatible con sensor físico Azure Kinect DK y simulador `--mock`.
  - **Receptor UDP No Bloqueante (`KinectUDPReceiver.cs`):** Componente receptor thread-safe que drena el buffer de red y entrega la pose, confianza, presencia corporal y distancia en profundidad (Z).
  - **Adaptador de Entrada Somatosensorial (`KinectFighterInput.cs`):** Implementación de `IFighterInput` con:
    1. **Control de Ryu:** Mapeo de gestos de puñetazo der/izq, patada der/izq, agachado, salto y bloqueo.
    2. **Auto-Spacing Asistido (Opción A):** Regulación suave de distancia de combate respecto a Ken (~1.35m) para enfoque 100% en ataques corporales y defensas.
    3. **Teclado Fallback en Paralelo:** Respaldo híbrido simultáneo con flechas y teclado numérico sin conflicto.
    4. **HUD de Telemetría Somatosensorial:** Badge arcade CPS-3 en pantalla con estado de conexión, gesto clasificado y tecla [F1]/[F2].
  - **Desacoplamiento de `DuelFighter.cs` y cableado en `JapanDuel.cs`:** Ahora `DuelFighter` recibe entradas a través de la interfaz desacoplada `IFighterInput inputProvider`, integrando a Ryu automáticamente con Kinect en el Modo Historia / Duelo de Japón.

* **2026-10-20 (Integración de Minijuegos y Modo Historia Ryu vs Ken):**
  - **Fusión de `minijuego-waypoint`:** Integrado el minijuego de sigilo por waypoints con Ryu, centinelas patrulleros, orbes de energía y portal Rinnegan.
  - **Fusión de `minijuego/lanzamiento-de-proyectil`:** Integrado el minijuego Neon Siege arcade con balística parabólica de proyectiles.
  - **Menú Principal Unificado:** Añadido submenú de Minijuegos en `MainMenuController.cs` para acceder y jugar directamente a ambos minijuegos.
  - **Modo Historia Ryu vs Ken:** Cinemática introductoria con pantalla negra, texto de máquina de escribir y lore del conflicto Ryu vs Ken previo al combate en Suzaku Castle.

* **2026-10-13 (Red de Transiciones Dirigidas 7x7 y Estudio de Grabación Cinemática):**
  - **Estudio de Transiciones (`Tools/record_transition_graph.py`):** Creada herramienta especializada con interfaz gráfica OpenCV y renderizado sagital/frontal retro CPS-3 para capturar secuencias continuas entre movimientos sin retorno intermedio a reposo.
  - **Matriz de Continuidad 7x7 (42 Aristas Dirigidas):** Modeladas todas las posibles transiciones entre las 7 acciones maestras (`idle`, `punch_right`, `punch_left`, `kick_right`, `kick_left`, `crouch`, `block`), con selector interactivo y contador de repeticiones en tiempo real.
  - **Simulador Cinemático Procedural (`--mock`):** Generador de esqueleto continuo a 30 FPS que emula la curva bimodal de intercambio de energía cinética ($A_{\text{pico}} \rightarrow T_{A \rightarrow B} \rightarrow B_{\text{pico}}$) para pruebas inmediatas sin hardware físico.
  - **Generador de Dataset Sintético (`--generate-synthetic`):** Función de generación en batch automatizada con almacenamiento estructurado en `Tools/dataset_transitions/` para alimentar los modelos predictivos de combos.
  - **Artefacto de Arquitectura:** Generado plan exhaustivo con los 7 grafos Mermaid individuales y formalización matemática en `PLAN_ENTRENADOR_TRANSICIONES_KINECT.md`.

* **2026-09-22 (Menú de Inicio Retro y Pantalla de Carga con Minijuego Cinemático DBZ Tenkaichi 3):**
  - **Menú Principal Arcade (`MainMenuController.cs`):** Navegación completa por teclado (`W`/`S`, `Flechas`, `Enter`/`Espacio`, `ESC`/`Backspace`), indicador animado con cursor retro (`>>`), escalado palpitante de opciones activas y efectos de sonido arcade (`Menu_Cursor_Select.wav`, `Menu_Confirm_Start.wav`).
  - **Ventana Modal "Próximamente" para Modo Historia:** Al seleccionar Modo Historia, se abre una ventana modal explicativa que indica que el modo requerirá el sensor Azure Kinect DK e IA somatosensorial en el Sprint 2, descartable con Enter/Espacio/Esc sin iniciar combate accidental.
  - **Estructura de Menú y Submenús:** Opciones principales `Modo Historia`, `Versus` (con submenú interactivo `Versus Bot (1P vs CPU)` y `Versus 2 Players (Local)` conectado al duelo Suzaku Castle) y botón `Salir`.
  - **Pantalla de Carga Ampliada y Minijuego DBZ Tenkaichi 3 (`LoadingScreenController.cs`, `LoadingMinigameManager.cs`):** Área de minijuego expandida a 1460x580 px con límites horizontales de 670 px, barra de progreso CPS-3 animada (0% a 100%), avatar 2D jugable (`MiniFighterController.cs`) con físicas de salto aumentadas (jumpForce = 620), desplazamiento ágil y puñetazos con sprites arcade de Ryu.
  - **Música de Pelea y Menú de Pausa en Duelo (`JapanDuel.cs`):** Incorporada música de fondo BGM para el combate de Suzaku Castle (`08_Kobu_Ryu_Stage.mp3` en `Resources/Audio/BGM_Japan.mp3`) con bucle activo. Sistema de pausa interactivo con tecla `ESC` o `P` que congela la física, reproduce SFX y permite elegir con teclado o ratón entre `Reanudar`, `Reiniciar Ronda` o `Volver al Menú Principal` (`MainMenu_Scene`).

* **2026-09-08 (Martes de Laboratorio - Sprint 1):**
  - Implementada la arquitectura desacoplada de entrada: `IFighterInput.cs`.
  - Creado el adaptador de teclado `KeyboardFighterInput.cs` con controles de movimiento, ataques y emulación de gestos.
  - Creado el adaptador somatosensorial `AzureKinectInput.cs` con cálculo cinemático de articulaciones 3D.
  - Creado el hardware bridge `AzureKinectBodyTracker.cs` con resolución automática de DLLs nativas y ONNX weights.
  - Creado el estudio de calibración interactivo `Tools/sf3_kinect_sagittal_visualizer.py` con esqueleto simplificado (13 articulaciones clave), diferenciación cromática anatómica (**Rojo = Lado Derecho, Azul = Lado Izquierdo, Cian = Tronco**), selector de posturas base (Perfil Izq/Der/Frontal), telemetría de patadas en profundidad (Z), catálogo completo de **51 animaciones de combate de Ryu** en 6 categorías, generación automática de snapshots de auditoría en `Tools/captured_pose_reviews/` y panel lateral flotante de review para inspeccionar la pose capturada en tiempo real.
  - Creado `KinectPoseMatcher.cs` con parser de poses línea a línea, evaluador de similitud biométrica (%) en tiempo real y vinculación directa al Animator de Ryu (`FighterAnimationTester` / `Ryu_Animator.controller`), reconociendo automáticamente por hash los 51 estados de animación.
  - Creada la escena de diagnóstico `Assets/StreetFighter3_ThirdStrike/Scenes/Test_AzureKinect_Body.unity`.
  - Rama activa: `feature/sp1-kevin-input-kinect` (#6).

* **2026-09-05:**
  - Creadas las 36 tareas atómicas de los Sprints 1 a 6 en `Devs/`.
  - Creado el sistema de sincronización y contexto para IAs en `Devs/Context/`.
  - Creada la Skill `.agent/skills/sf3-team-developer/SKILL.md`.
  - Creado el script de auto-configuración `Tools/setup_team_workspace.py`.
  - Sincronizados los 64 AnimationClips de Ryu en `Ryu_Animator.controller`.
