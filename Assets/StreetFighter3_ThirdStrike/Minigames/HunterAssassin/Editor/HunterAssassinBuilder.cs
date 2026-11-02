#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Minigame.HunterAssassin;
using Minigame.Waypoints;

namespace Minigame.HunterAssassin.Editor
{
    /// <summary>
    /// Constructor automatizado de la escena del minijuego de Waypoints estilo Hunter Assassin (2.5D Cenital).
    /// Genera un laberinto modular de 28m x 22m a 128 PPU exactos (cero solapamiento ni estiramiento),
    /// sombras ambientales proyectadas, salas interiores de madera, motor de navegación A* (TacticalPathfinder2D),
    /// gestor de efectos viscerales (sangre, anillos de corte, gemas magnéticas y balas trazadoras) y 10 guardias.
    /// </summary>
    public static class HunterAssassinBuilder
    {
        private const string SPRITES_DIR = "Assets/StreetFighter3_ThirdStrike/Minigames/HunterAssassin/Sprites";

        private const string SCENE_DIR = "Assets/StreetFighter3_ThirdStrike/Minigames/HunterAssassin";
        private const string SCENE_PATH_1 = "Assets/StreetFighter3_ThirdStrike/Minigames/HunterAssassin/HunterAssassin.unity";
        private const string SCENE_PATH_2 = "Assets/Scenes/HunterAssassin.unity";
        private const string SCENE_PATH_3 = "Assets/StreetFighter3_ThirdStrike/Scenes/minijuegowaypoint.unity";
        private const string SCENE_PATH_4 = "Assets/Scenes/minijuegowaypoint.unity";

        // Mapa táctico modular verificado de 28 columnas x 22 filas (1 celda = 1.0m x 1.0m exacto)
        // '#' = Muro concreto 2.5D | 'W' = Caja madera | 'G' = Contenedor militar verde | 'P' = Pilar cobertura
        // ',' = Sala con piso de madera | '.' = Piso concreto industrial | 'S' = Spawn de Ryu (-11.5, -8.5)
        private static readonly string[] LABYRINTH_MAP = new string[]
        {
            "############################", // row 0  (y = +10.5)
            "#......#...........#,,,,,,,#", // row 1  (y = +9.5)
            "#.WW...#..GG...GG..#.,WW,,.#", // row 2  (y = +8.5)
            "#.WW......GG...GG....,WW,,.#", // row 3  (y = +7.5)
            "#......#...........####..###", // row 4  (y = +6.5)
            "####..######...#####.......#", // row 5  (y = +5.5)
            "#,,,,,,#...........#..P..P.#", // row 6  (y = +4.5)
            "#,WW,,,..WW.###.WW....P..P.#", // row 7  (y = +3.5)
            "#,,,,,,..WW.###.WW.#..P..P.#", // row 8  (y = +2.5)
            "#,GG,,,#...........#.......#", // row 9  (y = +1.5)
            "####..####..###..######..###", // row 10 (y = +0.5)
            "#........#.......#.........#", // row 11 (y = -0.5)
            "#..P..P.....GGG.....GG.WW..#", // row 12 (y = -1.5)
            "#..P..P..#..GGG..#..GG.WW..#", // row 13 (y = -2.5)
            "#..P..P..#.......#.........#", // row 14 (y = -3.5)
            "#........###..####..#####..#", // row 15 (y = -4.5)
            "###..#####.......#..#,,,,,,#", // row 16 (y = -5.5)
            "#........#..WWW..#....,,WW,#", // row 17 (y = -6.5)
            "#.WW..GG....WWW.....#.,,WW,#", // row 18 (y = -7.5)
            "#.S...GG.#.......#..#,,,,,,#", // row 19 (y = -8.5)
            "#........#.......#.........#", // row 20 (y = -9.5)
            "############################"  // row 21 (y = -10.5)
        };

        [InitializeOnLoadMethod]
        private static void RegisterAutoBuildWatcher()
        {
            EditorApplication.update += CheckAutoBuildFlag;
        }

        private static void CheckAutoBuildFlag()
        {
            string flagPath = "Temp/build_hunter_assassin.flag";
            if (File.Exists(flagPath))
            {
                try
                {
                    File.Delete(flagPath);
                }
                catch { }
                Debug.Log("[Hunter Assassin] Flag detectado. Ejecutando BuildHunterAssassinScene()...");
                BuildHunterAssassinScene();
            }
        }

        [MenuItem("SF3 Tools/Minijuegos/Hunter Assassin/Generar Escena Hunter Assassin")]
        [MenuItem("SF3 Tools/Minijuegos/Actualizar Minijuego Waypoints a Hunter Assassin")]
        [MenuItem("Tools/Waypoints/Generar Escena Minijuego Waypoints (Hunter Assassin)")]
        [MenuItem("Tools/Hunter Assassin/Generar Escena Hunter Assassin")]
        public static void BuildHunterAssassinScene()
        {
            EnsureDirectories();
            Debug.Log("[Hunter Assassin] Construyendo laberinto táctico 2.5D con Waypoints A*, 10 guardias y VFX completos...");

            // 1. Importar sprites con Pixels Per Unit exactos (128 PPU = 1.0m exacto para bloques 128x128)
            Sprite playerIdle = LoadOrImportSprite($"{SPRITES_DIR}/player_topdown_idle.png", 128);
            Sprite playerWalk1 = LoadOrImportSprite($"{SPRITES_DIR}/player_topdown_walk1.png", 128);
            Sprite playerWalk2 = LoadOrImportSprite($"{SPRITES_DIR}/player_topdown_walk2.png", 128);
            Sprite playerAttack = LoadOrImportSprite($"{SPRITES_DIR}/player_topdown_attack.png", 128);
            Sprite playerDead = LoadOrImportSprite($"{SPRITES_DIR}/player_topdown_dead.png", 128);

            Sprite guardIdle = LoadOrImportSprite($"{SPRITES_DIR}/guard_topdown_idle.png", 128);
            Sprite guardWalk1 = LoadOrImportSprite($"{SPRITES_DIR}/guard_topdown_walk1.png", 128);
            Sprite guardWalk2 = LoadOrImportSprite($"{SPRITES_DIR}/guard_topdown_walk2.png", 128);
            Sprite guardShoot = LoadOrImportSprite($"{SPRITES_DIR}/guard_topdown_shoot.png", 128);
            Sprite guardDead = LoadOrImportSprite($"{SPRITES_DIR}/guard_topdown_dead.png", 128);

            Sprite crateWood = LoadOrImportSprite($"{SPRITES_DIR}/crate_wood.png", 128);
            Sprite crateGreen = LoadOrImportSprite($"{SPRITES_DIR}/crate_metal_green.png", 128);
            Sprite wallConcrete = LoadOrImportSprite($"{SPRITES_DIR}/wall_concrete_topdown.png", 128);
            Sprite pillarCover = LoadOrImportSprite($"{SPRITES_DIR}/pillar_cover.png", 128);

            Sprite floorConcrete = LoadOrImportSprite($"{SPRITES_DIR}/floor_concrete.png", 128); // 256px / 128 PPU = 2.0m x 2.0m
            Sprite floorWood = LoadOrImportSprite($"{SPRITES_DIR}/floor_wood.png", 256);         // 256px / 256 PPU = 1.0m x 1.0m

            Sprite dropShadow = LoadOrImportSprite($"{SPRITES_DIR}/shadow_drop.png", 128);
            Sprite bloodSplatter = LoadOrImportSprite($"{SPRITES_DIR}/blood_splatter.png", 128);
            Sprite shockwaveRing = LoadOrImportSprite($"{SPRITES_DIR}/shockwave_ring.png", 128);
            Sprite gemPickup = LoadOrImportSprite($"{SPRITES_DIR}/gem_pickup.png", 128);
            Sprite arrowHead = LoadOrImportSprite($"{SPRITES_DIR}/arrow_head.png", 128);
            Sprite targetLock = LoadOrImportSprite($"{SPRITES_DIR}/target_lock_ring.png", 128);
            Sprite bulletTracer = LoadOrImportSprite($"{SPRITES_DIR}/bullet_tracer.png", 128);
            Sprite crosshairIcon = LoadOrImportSprite($"{SPRITES_DIR}/ui_crosshair.png", 128);

            // 2. Nueva escena limpia
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = new GameObject("HunterAssassin_Root");

            Vector3 ryuSpawnPos = CellToWorld(2, 19); // (-11.5f, -8.5f, 0f)

            // 3. Cámara Ortográfica Cenital con Zoom Táctico estilo Hunter Assassin
            GameObject camObj = new GameObject("MainCamera");
            camObj.tag = "MainCamera";
            camObj.transform.SetParent(root.transform);
            camObj.transform.localPosition = new Vector3(-5.2f, -5.8f, -10f);
            Camera cam = camObj.AddComponent<Camera>();
            cam.orthographic = true;
            cam.orthographicSize = 5.4f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.08f, 0.11f, 1f);
            camObj.AddComponent<AudioListener>();

            HunterCameraFollow camFollow = camObj.AddComponent<HunterCameraFollow>();

            // 4. Suelo Base de Concreto Industrial + Salas Interiores de Madera
            GameObject floorRoot = new GameObject("FloorGrid");
            floorRoot.transform.SetParent(root.transform);
            BuildConcreteFloor(floorRoot.transform, floorConcrete);
            BuildInteriorWoodRooms(floorRoot.transform, floorWood);

            // 5. Construcción Modular del Laberinto 28x22 con Sombras Ambientales 2.5D
            GameObject envRoot = new GameObject("Environment");
            envRoot.transform.SetParent(root.transform);
            GameObject wallsRoot = new GameObject("Walls_Concrete");
            wallsRoot.transform.SetParent(envRoot.transform);
            GameObject cratesRoot = new GameObject("Cover_CratesAndContainers");
            cratesRoot.transform.SetParent(envRoot.transform);
            GameObject pillarsRoot = new GameObject("Cover_Pillars");
            pillarsRoot.transform.SetParent(envRoot.transform);

            for (int r = 0; r < LABYRINTH_MAP.Length; r++)
            {
                string rowStr = LABYRINTH_MAP[r];
                for (int c = 0; c < rowStr.Length; c++)
                {
                    char cell = rowStr[c];
                    Vector3 worldPos = CellToWorld(c, r);

                    if (cell == '#')
                    {
                        CreateModularBlock(wallsRoot.transform, $"Wall_{c}_{r}", wallConcrete, dropShadow, worldPos, new Vector2(0.98f, 0.98f));
                    }
                    else if (cell == 'W')
                    {
                        CreateModularBlock(cratesRoot.transform, $"WoodCrate_{c}_{r}", crateWood, dropShadow, worldPos, new Vector2(0.96f, 0.96f));
                    }
                    else if (cell == 'G')
                    {
                        CreateModularBlock(cratesRoot.transform, $"GreenCargo_{c}_{r}", crateGreen, dropShadow, worldPos, new Vector2(0.96f, 0.96f));
                    }
                    else if (cell == 'P')
                    {
                        CreateModularBlock(pillarsRoot.transform, $"Pillar_{c}_{r}", pillarCover, dropShadow, worldPos, new Vector2(0.84f, 0.84f));
                    }
                    else if (cell == 'S')
                    {
                        ryuSpawnPos = worldPos;
                    }
                }
            }

            Physics2D.SyncTransforms();

            // 6. Sistemas Globales: Pathfinding A* (0.25m resolución), Efectos Viscerales y Alerta Acústica
            GameObject pathfinderObj = new GameObject("TacticalPathfinder2D");
            pathfinderObj.transform.SetParent(root.transform);
            TacticalPathfinder2D pathfinder = pathfinderObj.AddComponent<TacticalPathfinder2D>();
            pathfinder.ConfigureArena(new Vector2(-14.0f, -11.0f), new Vector2(14.0f, 11.0f), 0.25f, 0.28f);

            GameObject vfxObj = new GameObject("HunterVFXManager");
            vfxObj.transform.SetParent(root.transform);
            HunterVFXManager vfxManager = vfxObj.AddComponent<HunterVFXManager>();
            vfxManager.ConfigureSprites(bloodSplatter, shockwaveRing, gemPickup, bulletTracer);

            GameObject alertSysObj = new GameObject("StealthAlertManager");
            alertSysObj.transform.SetParent(root.transform);
            alertSysObj.AddComponent<StealthAlertManager>();

            // 7. Circuitos de Patrulla por Waypoints para los 10 Guardias (100% libres de colisión)
            GameObject circuitsRoot = new GameObject("WaypointCircuits");
            circuitsRoot.transform.SetParent(root.transform);

            WaypointCircuit c01 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G01_SW_EntryPatrol", new Vector2Int[] {
                new Vector2Int(4, 20), new Vector2Int(8, 20), new Vector2Int(8, 17), new Vector2Int(4, 17)
            }, WaypointTraversalMode.Loop);

            WaypointCircuit c02 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G02_WestPillarHall", new Vector2Int[] {
                new Vector2Int(1, 15), new Vector2Int(8, 15), new Vector2Int(8, 11), new Vector2Int(1, 11)
            }, WaypointTraversalMode.Loop);

            WaypointCircuit c03 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G03_WestWoodOffice", new Vector2Int[] {
                new Vector2Int(5, 9), new Vector2Int(5, 6), new Vector2Int(1, 6)
            }, WaypointTraversalMode.PingPong);

            WaypointCircuit c04 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G04_NW_Warehouse", new Vector2Int[] {
                new Vector2Int(5, 4), new Vector2Int(5, 1), new Vector2Int(1, 1), new Vector2Int(1, 4)
            }, WaypointTraversalMode.PingPong);

            WaypointCircuit c05 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G05_NorthContainerBay", new Vector2Int[] {
                new Vector2Int(8, 1), new Vector2Int(17, 1), new Vector2Int(17, 4), new Vector2Int(8, 4)
            }, WaypointTraversalMode.Loop);

            WaypointCircuit c06 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G06_CentralBunker", new Vector2Int[] {
                new Vector2Int(11, 6), new Vector2Int(15, 6), new Vector2Int(15, 9), new Vector2Int(11, 9)
            }, WaypointTraversalMode.PingPong);

            WaypointCircuit c07 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G07_SouthCrateCourtyard", new Vector2Int[] {
                new Vector2Int(10, 16), new Vector2Int(16, 16), new Vector2Int(16, 20), new Vector2Int(10, 20)
            }, WaypointTraversalMode.Loop);

            WaypointCircuit c08 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G08_MidEastCargo", new Vector2Int[] {
                new Vector2Int(19, 11), new Vector2Int(26, 11), new Vector2Int(26, 14), new Vector2Int(19, 14)
            }, WaypointTraversalMode.Loop);

            WaypointCircuit c09 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G09_EastPillarArena", new Vector2Int[] {
                new Vector2Int(20, 5), new Vector2Int(26, 5), new Vector2Int(26, 9), new Vector2Int(20, 9)
            }, WaypointTraversalMode.PingPong);

            WaypointCircuit c10 = CreateGridCircuit(circuitsRoot.transform, "Circuit_G10_NE_CommandRoom", new Vector2Int[] {
                new Vector2Int(20, 3), new Vector2Int(20, 1), new Vector2Int(26, 1), new Vector2Int(26, 3)
            }, WaypointTraversalMode.PingPong);

            // 8. Jugador (Ryu Ninja Top-Down) con Ruta Curva Naranja A* + Barra Flotante 1000 HP
            GameObject playerObj = new GameObject("Player_Ryu_TopDown");
            playerObj.transform.SetParent(root.transform);
            playerObj.transform.localPosition = ryuSpawnPos;

            SpriteRenderer playerRenderer = playerObj.AddComponent<SpriteRenderer>();
            playerRenderer.sortingOrder = 11;
            playerRenderer.sprite = playerIdle;

            Rigidbody2D playerRb = playerObj.AddComponent<Rigidbody2D>();
            playerRb.bodyType = RigidbodyType2D.Dynamic;
            playerRb.gravityScale = 0f;
            playerRb.freezeRotation = true;
            playerRb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            playerRb.interpolation = RigidbodyInterpolation2D.Interpolate;

            CircleCollider2D playerCol = playerObj.AddComponent<CircleCollider2D>();
            playerCol.radius = 0.27f;
            playerCol.offset = Vector2.zero;

            HunterPlayerController playerController = playerObj.AddComponent<HunterPlayerController>();
            playerController.ConfigureTopDownSprites(playerIdle, new Sprite[] { playerWalk1, playerWalk2 }, playerAttack, playerDead);
            playerController.ConfigurePathVisualSprites(arrowHead, targetLock);
            playerController.SetBounds(new Rect(-13.2f, -10.2f, 26.4f, 20.4f));

            camFollow.SetTarget(playerObj.transform, new Vector2(-5.2f, -5.8f), new Vector2(5.2f, 5.8f));

            // 9. Instanciar los 10 Guardias con Linternas Volumétricas de 72 Rayos y Ráfagas Reales
            GameObject guardsRoot = new GameObject("Guards");
            guardsRoot.transform.SetParent(root.transform);
            List<HunterGuardNPC> guardList = new List<HunterGuardNPC>(10);

            Sprite[] guardWalkFrames = new Sprite[] { guardWalk1, guardWalk2 };

            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_01_SW_EntryPatrol", c01, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.15f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_02_WestPillarHall", c02, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.25f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_03_WestWoodOffice", c03, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.10f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_04_NW_Warehouse", c04, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.25f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_05_NorthContainerBay", c05, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.40f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_06_CentralBunker", c06, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.20f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_07_SouthCrateCourtyard", c07, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.30f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_08_MidEastCargo", c08, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.35f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_09_EastPillarArena", c09, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.35f));
            guardList.Add(CreatePhysicalGuard(guardsRoot.transform, "Guard_10_NE_CommandRoom", c10, playerController, guardIdle, guardWalkFrames, guardShoot, guardDead, 2.25f));

            playerController.SetGuardsRegistry(guardList);

            // 10. UI Canvas estilo Hunter Assassin (0/10 objetivos, contador de gemas celestes, cronómetro y cartel de resultado)
            CanvasReferences ui = BuildHunterAssassinTopDownUI(root.transform, crosshairIcon, gemPickup, guardList.Count);

            // 11. Manager de Nivel Único Autocontenido
            GameObject managerObj = new GameObject("HunterAssassinManager");
            managerObj.transform.SetParent(root.transform);
            HunterAssassinManager manager = managerObj.AddComponent<HunterAssassinManager>();
            manager.SetReferences(playerController, guardList, null, ryuSpawnPos);
            manager.SetUIReferences(
                ui.StatusText,
                ui.TargetsText,
                ui.TimerText,
                ui.ControlsText,
                ui.HealthText,
                ui.GemsText,
                ui.CenterBannerObj,
                ui.CenterBannerTitle,
                ui.CenterBannerSub
            );

            EditorUtility.SetDirty(playerController);
            EditorUtility.SetDirty(pathfinder);
            EditorUtility.SetDirty(vfxManager);
            EditorUtility.SetDirty(manager);

            // 12. Guardar en todas las rutas del minijuego de Waypoints / Hunter Assassin
            EditorSceneManager.SaveScene(scene, SCENE_PATH_1);
            EditorSceneManager.SaveScene(scene, SCENE_PATH_2);
            EditorSceneManager.SaveScene(scene, SCENE_PATH_3);
            EditorSceneManager.SaveScene(scene, SCENE_PATH_4);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            EditorSceneManager.OpenScene(SCENE_PATH_3);
            Debug.Log("[Hunter Assassin] ¡Escena minijuegowaypoint regenerada con éxito (Laberinto 28x22, A* Waypoints, 10 Guardias, Gemas y Sombras 2.5D)!");
        }

        private static Vector3 CellToWorld(int col, int row)
        {
            return new Vector3(-13.5f + col, 10.5f - row, 0f);
        }

        private static void BuildConcreteFloor(Transform parent, Sprite concreteSprite)
        {
            // Anillo exterior oscuro para evitar bandas vacías en relaciones de aspecto ultra-anchas
            for (int x = -19; x <= 19; x += 2)
            {
                for (int y = -14; y <= 14; y += 2)
                {
                    bool insideArena = (x >= -13 && x <= 13 && y >= -10 && y <= 10);
                    GameObject tile = new GameObject(insideArena ? $"Concrete_{x}_{y}" : $"OuterFloor_{x}_{y}");
                    tile.transform.SetParent(parent);
                    tile.transform.localPosition = new Vector3(x, y, 0f);
                    tile.transform.localScale = Vector3.one;

                    SpriteRenderer sr = tile.AddComponent<SpriteRenderer>();
                    sr.sprite = concreteSprite;
                    sr.sortingOrder = 0;
                    sr.color = insideArena
                        ? new Color(0.76f, 0.80f, 0.85f, 1f)
                        : new Color(0.24f, 0.28f, 0.34f, 1f);
                }
            }
        }

        private static void BuildInteriorWoodRooms(Transform parent, Sprite woodSprite)
        {
            GameObject woodGroup = new GameObject("InteriorWoodFloors");
            woodGroup.transform.SetParent(parent);

            // Sala Oeste (Oficina Táctica): cols 1..6, rows 6..9
            FillWoodRect(woodGroup.transform, woodSprite, 1, 6, 6, 9);
            // Sala Noreste (Centro de Mando): cols 20..26, rows 1..3
            FillWoodRect(woodGroup.transform, woodSprite, 20, 26, 1, 3);
            // Sala Sureste (Depósito Interior): cols 21..26, rows 16..19
            FillWoodRect(woodGroup.transform, woodSprite, 21, 26, 16, 19);
        }

        private static void FillWoodRect(Transform parent, Sprite woodSprite, int cMin, int cMax, int rMin, int rMax)
        {
            for (int r = rMin; r <= rMax; r++)
            {
                for (int c = cMin; c <= cMax; c++)
                {
                    GameObject wTile = new GameObject($"Wood_{c}_{r}");
                    wTile.transform.SetParent(parent);
                    wTile.transform.localPosition = CellToWorld(c, r);
                    wTile.transform.localScale = Vector3.one;

                    SpriteRenderer sr = wTile.AddComponent<SpriteRenderer>();
                    sr.sprite = woodSprite;
                    sr.sortingOrder = 1;
                    sr.color = new Color(0.88f, 0.84f, 0.80f, 1f);
                }
            }
        }

        private static void CreateModularBlock(Transform parent, string name, Sprite sprite, Sprite shadowSprite, Vector3 pos, Vector2 colliderSize)
        {
            GameObject obj = new GameObject(name);
            obj.transform.SetParent(parent);
            obj.transform.localPosition = pos;
            obj.transform.localScale = Vector3.one; // Escala 1:1 pura: cero distorsión de bordes

            SpriteRenderer sr = obj.AddComponent<SpriteRenderer>();
            sr.sprite = sprite;
            sr.sortingOrder = 6;

            BoxCollider2D box = obj.AddComponent<BoxCollider2D>();
            box.size = colliderSize;

            if (shadowSprite != null)
            {
                GameObject sh = new GameObject("DropShadow");
                sh.transform.SetParent(obj.transform, false);
                sh.transform.localPosition = new Vector3(0.14f, -0.16f, 0f);
                sh.transform.localScale = new Vector3(1.08f, 1.08f, 1f);

                SpriteRenderer shSr = sh.AddComponent<SpriteRenderer>();
                shSr.sprite = shadowSprite;
                shSr.sortingOrder = 2;
            }
        }

        private static WaypointCircuit CreateGridCircuit(Transform parent, string name, Vector2Int[] gridCells, WaypointTraversalMode mode)
        {
            GameObject cObj = new GameObject(name);
            cObj.transform.SetParent(parent);
            WaypointCircuit circuit = cObj.AddComponent<WaypointCircuit>();

            Transform[] nodes = new Transform[gridCells.Length];
            for (int i = 0; i < gridCells.Length; i++)
            {
                GameObject node = new GameObject($"WP_{i + 1}");
                node.transform.SetParent(cObj.transform);
                node.transform.localPosition = CellToWorld(gridCells[i].x, gridCells[i].y);
                nodes[i] = node.transform;
            }

            circuit.SetCustomWaypoints(nodes, mode);
            return circuit;
        }

        private static HunterGuardNPC CreatePhysicalGuard(Transform parent, string name, WaypointCircuit circuit,
            HunterPlayerController player, Sprite idle, Sprite[] walk, Sprite shoot, Sprite dead, float speed)
        {
            Vector3 startPos = circuit.GetPosition(0);

            GameObject guardObj = new GameObject(name);
            guardObj.transform.SetParent(parent);
            guardObj.transform.localPosition = startPos;

            SpriteRenderer sr = guardObj.AddComponent<SpriteRenderer>();
            sr.sortingOrder = 10;
            sr.sprite = idle;

            Rigidbody2D rb = guardObj.AddComponent<Rigidbody2D>();
            rb.bodyType = RigidbodyType2D.Dynamic;
            rb.gravityScale = 0f;
            rb.freezeRotation = true;
            rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            rb.interpolation = RigidbodyInterpolation2D.Interpolate;

            CircleCollider2D col = guardObj.AddComponent<CircleCollider2D>();
            col.radius = 0.28f;
            col.offset = Vector2.zero;

            // Linterna volumétrica desde la boca del rifle
            GameObject coneObj = new GameObject("VisionCone");
            coneObj.transform.SetParent(guardObj.transform);
            coneObj.transform.localPosition = new Vector3(0.05f, 0.36f, 0f);

            DynamicVisionCone2D visionCone = coneObj.AddComponent<DynamicVisionCone2D>();
            visionCone.Configure(62f, 4.9f, ~0);

            HunterGuardNPC guard = guardObj.AddComponent<HunterGuardNPC>();
            guard.ConfigureTopDownSprites(idle, walk, shoot, dead);
            guard.SetTargetPlayer(player);
            SetPrivateField(guard, "circuit", circuit);
            SetPrivateField(guard, "visionCone", visionCone);
            SetPrivateField(guard, "patrolSpeed", speed);
            SetPrivateField(guard, "investigateSpeed", speed * 1.42f);

            EditorUtility.SetDirty(guard);
            return guard;
        }

        private struct CanvasReferences
        {
            public Text StatusText;
            public Text TargetsText;
            public Text HealthText;
            public Text TimerText;
            public Text GemsText;
            public Text ControlsText;
            public GameObject CenterBannerObj;
            public Text CenterBannerTitle;
            public Text CenterBannerSub;
        }

        private static CanvasReferences BuildHunterAssassinTopDownUI(Transform parent, Sprite crosshairIcon, Sprite gemIcon, int totalTargets)
        {
            CanvasReferences refs = new CanvasReferences();

            GameObject canvasObj = new GameObject("Minigame_Canvas");
            canvasObj.transform.SetParent(parent);
            Canvas canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 30;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;

            canvasObj.AddComponent<GraphicRaycaster>();

            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font == null) font = Resources.GetBuiltinResource<Font>("Arial.ttf");

            // 1. Insignia Superior Izquierda: Mira Verde + Conteo 0/10 (idéntico al video)
            GameObject targetBadgeObj = new GameObject("TargetBadge_TopLeft");
            targetBadgeObj.transform.SetParent(canvasObj.transform, false);
            RectTransform badgeRt = targetBadgeObj.AddComponent<RectTransform>();
            badgeRt.anchorMin = new Vector2(0f, 1f);
            badgeRt.anchorMax = new Vector2(0f, 1f);
            badgeRt.pivot = new Vector2(0f, 1f);
            badgeRt.anchoredPosition = new Vector2(34f, -24f);
            badgeRt.sizeDelta = new Vector2(250f, 68f);

            Image badgeBg = targetBadgeObj.AddComponent<Image>();
            badgeBg.color = new Color(0.05f, 0.08f, 0.12f, 0.78f);
            badgeBg.raycastTarget = false;

            GameObject iconObj = new GameObject("CrosshairIcon");
            iconObj.transform.SetParent(targetBadgeObj.transform, false);
            RectTransform iconRt = iconObj.AddComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.pivot = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(12f, 0f);
            iconRt.sizeDelta = new Vector2(50f, 50f);

            Image iconImg = iconObj.AddComponent<Image>();
            iconImg.sprite = crosshairIcon;
            iconImg.raycastTarget = false;

            refs.TargetsText = CreateSafeUIText("TargetsCountText", targetBadgeObj.transform, $"0/{totalTargets}", font, 38, FontStyle.Bold, Color.white);
            RectTransform targetsRt = refs.TargetsText.rectTransform;
            targetsRt.anchorMin = new Vector2(0f, 0.5f);
            targetsRt.anchorMax = new Vector2(0f, 0.5f);
            targetsRt.pivot = new Vector2(0f, 0.5f);
            targetsRt.anchoredPosition = new Vector2(74f, 1f);
            targetsRt.sizeDelta = new Vector2(165f, 58f);
            refs.TargetsText.alignment = TextAnchor.MiddleLeft;

            // 2. Panel Superior Central (Estado Táctico + Salud)
            GameObject topCenterObj = new GameObject("TopCenterPanel");
            topCenterObj.transform.SetParent(canvasObj.transform, false);
            RectTransform tcRt = topCenterObj.AddComponent<RectTransform>();
            tcRt.anchorMin = new Vector2(0.5f, 1f);
            tcRt.anchorMax = new Vector2(0.5f, 1f);
            tcRt.pivot = new Vector2(0.5f, 1f);
            tcRt.anchoredPosition = new Vector2(0f, -20f);
            tcRt.sizeDelta = new Vector2(720f, 64f);

            Image tcBg = topCenterObj.AddComponent<Image>();
            tcBg.color = new Color(0.04f, 0.07f, 0.11f, 0.86f);
            tcBg.raycastTarget = false;

            refs.StatusText = CreateSafeUIText("StatusText", topCenterObj.transform, "TRAZA TU RUTA CON CLIC O MARCA UN GUARDIA PARA EMBOSCARLO", font, 17, FontStyle.Bold, new Color(1f, 0.90f, 0.28f));
            RectTransform statusRt = refs.StatusText.rectTransform;
            statusRt.anchorMin = new Vector2(0.5f, 0.5f);
            statusRt.anchorMax = new Vector2(0.5f, 0.5f);
            statusRt.pivot = new Vector2(0.5f, 0.5f);
            statusRt.anchoredPosition = new Vector2(0f, 12f);
            statusRt.sizeDelta = new Vector2(690f, 28f);
            refs.StatusText.alignment = TextAnchor.MiddleCenter;

            refs.HealthText = CreateSafeUIText("HealthText", topCenterObj.transform, "VIDA: 1000/1000", font, 17, FontStyle.Bold, new Color(0.25f, 0.96f, 0.48f));
            RectTransform hpRt = refs.HealthText.rectTransform;
            hpRt.anchorMin = new Vector2(0.5f, 0.5f);
            hpRt.anchorMax = new Vector2(0.5f, 0.5f);
            hpRt.pivot = new Vector2(0.5f, 0.5f);
            hpRt.anchoredPosition = new Vector2(0f, -14f);
            hpRt.sizeDelta = new Vector2(690f, 24f);
            refs.HealthText.alignment = TextAnchor.MiddleCenter;

            // 3. Panel Superior Derecho: Gemas Celestes (Hunter Assassin) + Cronómetro
            GameObject topRightObj = new GameObject("TopRightGemsAndTimer");
            topRightObj.transform.SetParent(canvasObj.transform, false);
            RectTransform trRt = topRightObj.AddComponent<RectTransform>();
            trRt.anchorMin = new Vector2(1f, 1f);
            trRt.anchorMax = new Vector2(1f, 1f);
            trRt.pivot = new Vector2(1f, 1f);
            trRt.anchoredPosition = new Vector2(-34f, -24f);
            trRt.sizeDelta = new Vector2(290f, 68f);

            Image trBg = topRightObj.AddComponent<Image>();
            trBg.color = new Color(0.05f, 0.08f, 0.12f, 0.78f);
            trBg.raycastTarget = false;

            GameObject gemIconObj = new GameObject("GemIcon");
            gemIconObj.transform.SetParent(topRightObj.transform, false);
            RectTransform gemIconRt = gemIconObj.AddComponent<RectTransform>();
            gemIconRt.anchorMin = new Vector2(0f, 0.5f);
            gemIconRt.anchorMax = new Vector2(0f, 0.5f);
            gemIconRt.pivot = new Vector2(0f, 0.5f);
            gemIconRt.anchoredPosition = new Vector2(14f, 0f);
            gemIconRt.sizeDelta = new Vector2(40f, 40f);

            Image gemImg = gemIconObj.AddComponent<Image>();
            gemImg.sprite = gemIcon;
            gemImg.raycastTarget = false;

            refs.GemsText = CreateSafeUIText("GemsCountText", topRightObj.transform, "0", font, 32, FontStyle.Bold, new Color(0.45f, 0.92f, 1.0f));
            RectTransform gemsRt = refs.GemsText.rectTransform;
            gemsRt.anchorMin = new Vector2(0f, 0.5f);
            gemsRt.anchorMax = new Vector2(0f, 0.5f);
            gemsRt.pivot = new Vector2(0f, 0.5f);
            gemsRt.anchoredPosition = new Vector2(62f, 0f);
            gemsRt.sizeDelta = new Vector2(95f, 50f);
            refs.GemsText.alignment = TextAnchor.MiddleLeft;

            refs.TimerText = CreateSafeUIText("TimerText", topRightObj.transform, "00:00", font, 26, FontStyle.Bold, new Color(0.85f, 0.92f, 0.98f));
            RectTransform timerRt = refs.TimerText.rectTransform;
            timerRt.anchorMin = new Vector2(1f, 0.5f);
            timerRt.anchorMax = new Vector2(1f, 0.5f);
            timerRt.pivot = new Vector2(1f, 0.5f);
            timerRt.anchoredPosition = new Vector2(-16f, 0f);
            timerRt.sizeDelta = new Vector2(110f, 50f);
            refs.TimerText.alignment = TextAnchor.MiddleRight;

            // 4. Cartel Central de Victoria / Derrota (oculto al jugar)
            GameObject bannerObj = new GameObject("CenterResultBanner");
            bannerObj.transform.SetParent(canvasObj.transform, false);
            RectTransform bannerRt = bannerObj.AddComponent<RectTransform>();
            bannerRt.anchorMin = new Vector2(0.5f, 0.5f);
            bannerRt.anchorMax = new Vector2(0.5f, 0.5f);
            bannerRt.pivot = new Vector2(0.5f, 0.5f);
            bannerRt.anchoredPosition = Vector2.zero;
            bannerRt.sizeDelta = new Vector2(780f, 210f);

            Image bannerBg = bannerObj.AddComponent<Image>();
            bannerBg.color = new Color(0.03f, 0.06f, 0.10f, 0.94f);
            bannerBg.raycastTarget = false;

            Outline bannerBorder = bannerObj.AddComponent<Outline>();
            bannerBorder.effectColor = new Color(0.25f, 0.90f, 0.55f, 0.85f);
            bannerBorder.effectDistance = new Vector2(3f, -3f);

            refs.CenterBannerTitle = CreateSafeUIText("BannerTitle", bannerObj.transform, "¡NIVEL COMPLETADO!", font, 42, FontStyle.Bold, new Color(0.28f, 0.98f, 0.54f));
            RectTransform btRt = refs.CenterBannerTitle.rectTransform;
            btRt.anchorMin = new Vector2(0.5f, 0.5f);
            btRt.anchorMax = new Vector2(0.5f, 0.5f);
            btRt.pivot = new Vector2(0.5f, 0.5f);
            btRt.anchoredPosition = new Vector2(0f, 38f);
            btRt.sizeDelta = new Vector2(720f, 60f);
            refs.CenterBannerTitle.alignment = TextAnchor.MiddleCenter;

            refs.CenterBannerSub = CreateSafeUIText("BannerSub", bannerObj.transform, "", font, 22, FontStyle.Normal, new Color(0.90f, 0.94f, 0.98f));
            RectTransform bsRt = refs.CenterBannerSub.rectTransform;
            bsRt.anchorMin = new Vector2(0.5f, 0.5f);
            bsRt.anchorMax = new Vector2(0.5f, 0.5f);
            bsRt.pivot = new Vector2(0.5f, 0.5f);
            bsRt.anchoredPosition = new Vector2(0f, -34f);
            bsRt.sizeDelta = new Vector2(720f, 90f);
            refs.CenterBannerSub.alignment = TextAnchor.MiddleCenter;

            bannerObj.SetActive(false);
            refs.CenterBannerObj = bannerObj;

            // 5. Pie de Controles
            GameObject footerObj = new GameObject("FooterControls");
            footerObj.transform.SetParent(canvasObj.transform, false);
            RectTransform footerRt = footerObj.AddComponent<RectTransform>();
            footerRt.anchorMin = new Vector2(0.5f, 0f);
            footerRt.anchorMax = new Vector2(0.5f, 0f);
            footerRt.pivot = new Vector2(0.5f, 0f);
            footerRt.anchoredPosition = new Vector2(0f, 14f);
            footerRt.sizeDelta = new Vector2(1140f, 40f);

            Image footerBg = footerObj.AddComponent<Image>();
            footerBg.color = new Color(0.04f, 0.06f, 0.10f, 0.86f);
            footerBg.raycastTarget = false;

            refs.ControlsText = CreateSafeUIText(
                "ControlsText",
                footerObj.transform,
                "[Clic en piso / Guardia] Ruta A*  |  [WASD] Mover  |  [Espacio / E / Clic Der] Asesinar  |  [R] Reiniciar  |  [ESC] Menú",
                font,
                16,
                FontStyle.Normal,
                new Color(0.86f, 0.90f, 0.94f)
            );
            RectTransform controlsRt = refs.ControlsText.rectTransform;
            controlsRt.anchorMin = new Vector2(0.5f, 0.5f);
            controlsRt.anchorMax = new Vector2(0.5f, 0.5f);
            controlsRt.pivot = new Vector2(0.5f, 0.5f);
            controlsRt.anchoredPosition = Vector2.zero;
            controlsRt.sizeDelta = new Vector2(1120f, 34f);
            refs.ControlsText.alignment = TextAnchor.MiddleCenter;

            return refs;
        }

        private static Text CreateSafeUIText(string name, Transform parent, string content, Font font, int size, FontStyle style, Color color)
        {
            GameObject textObj = new GameObject(name);
            textObj.transform.SetParent(parent, false);
            textObj.AddComponent<RectTransform>();

            Text t = textObj.AddComponent<Text>();
            t.text = content;
            t.font = font;
            t.fontSize = size;
            t.fontStyle = style;
            t.color = color;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;

            Outline outline = textObj.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.95f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);

            return t;
        }

        private static Sprite LoadOrImportSprite(string path, int ppu = 128)
        {
            TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
            if (importer == null)
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                importer = AssetImporter.GetAtPath(path) as TextureImporter;
            }

            if (importer != null && (importer.textureType != TextureImporterType.Sprite || Mathf.RoundToInt(importer.spritePixelsPerUnit) != ppu))
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = ppu;
                importer.mipmapEnabled = false;
                importer.filterMode = FilterMode.Bilinear;
                importer.alphaIsTransparency = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Sprite>(path);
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
                Debug.LogWarning($"[Hunter Assassin Builder] Campo no encontrado: {fieldName} en {target.GetType().Name}");
            }
        }

        private static void EnsureDirectories()
        {
            if (!Directory.Exists(SCENE_DIR)) Directory.CreateDirectory(SCENE_DIR);
            string dir2 = Path.GetDirectoryName(SCENE_PATH_2);
            if (!string.IsNullOrEmpty(dir2) && !Directory.Exists(dir2)) Directory.CreateDirectory(dir2);
        }
    }
}
#endif
