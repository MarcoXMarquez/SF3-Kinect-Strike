# 16. Guía Técnica de Optimización del Pipeline de Body Tracking con Azure Kinect DK (ToF, GPU RTX, Sincronización y Filtrado Matemático)

Esta guía documenta la arquitectura de optimización implementada en **SF3-Kinect-Strike** (Python + Unity C#, con bloques nativos de referencia en C++) para eliminar el **ruido de alta frecuencia (jitter)**, los **saltos articulares por oclusión/outliers** y la **latencia de inferencia**, garantizando además que el proyecto utilice automáticamente la GPU dedicada (**NVIDIA GeForce RTX 3050 Laptop 4 GB**) incluso con el ahorro de batería de Windows activo.

---

## 1. Entorno e Infrarrojo (Sensor Time-of-Flight a 940 nm)

El Azure Kinect DK calcula la profundidad por **Time-of-Flight de onda continua modulada en amplitud (AMCW ToF)** iluminando la escena con diodos láser VCSEL en el infrarrojo cercano ($\lambda \approx 940\text{ nm}$). Cualquier perturbación óptica sobre esa banda degrada las coordenadas 3D antes de entrar a la red neuronal de `k4abt`.

### 1.1 Protocolo de Verificación Ambiental

1. **Rango de operación recomendado (`0.5 m – 3.5 m` en `NFOV_UNBINNED`):**
   - El modo óptimo para seguimiento corporal es **`K4A_DEPTH_MODE_NFOV_UNBINNED`** ($640 \times 576$ px, rango nominal $0.50\text{ m} - 3.86\text{ m}$ a $30\text{ FPS}$).
   - **Ventana válida ToF:** mantener la pelvis en $Z \in [0.50, 3.50]\text{ m}$ (por encima de $3.5\text{ m}$ cae la relación señal/ruido $\propto 1/Z^2$; por debajo de $0.5\text{ m}$ satura el fotodiodo).
   - **Zona dulce para combate de cuerpo completo:** $Z \in [1.50, 3.20]\text{ m}$, donde el FOV vertical ($65^\circ$) captura cabeza y pies simultáneamente sin recortar patadas ni saltos.
2. **Mitigación de saturación por irradiancia solar e IR parásito:**
   - La radiación solar directa contiene alta densidad espectral en $940\text{ nm}$ y satura los píxeles del sensor (`IR >= 60000 ADU`), anulando la medición de fase (`depth == 0`).
   - **Acción:** bloquear luz solar directa con cortinas opacas y evitar lámparas halógenas/incandescentes apuntando al área de captura (la iluminación LED blanca doméstica no emite en $940\text{ nm}$ y es ideal).
3. **Superficies especulares y materiales absorbentes:**
   - Espejos, mamparas de vidrio, televisores detrás del jugador o pisos de porcelanato pulido desvían el haz láser provocando **fantasmas especulares** (esqueletos duplicados) o pies hundidos bajo el suelo.
   - **Acción:** cubrir espejos visibles en el cono de visión y colocar un **tapete mate / tatami** si el piso refleja como espejo. Evitar ropa negra brillante de neopreno/cuero sintético.
4. **Error *Multipath* (rebotes múltiples):**
   - Si el jugador pelea pegado a una esquina cerrada ($< 0.6\text{ m}$ de paredes laterales), los fotones que rebotan *pared $\rightarrow$ jugador $\rightarrow$ lente* llegan con retardo extra y "empujan" las articulaciones hacia atrás. Dejar al menos $0.8\text{ m}$ libres alrededor.
5. **Auditoría cuantitativa automática en código:**
   - El módulo [`Tools/kinect_stabilizer/environment_ir_check.py`](../../../../../Tools/kinect_stabilizer/environment_ir_check.py) evalúa periódicamente el porcentaje de píxeles saturados (`IR >= 60000`) y huecos (`depth == 0`) en la región central, mostrando el estado `IR: OK / WARN / CRITICAL` en el HUD y en el paquete UDP hacia Unity.

---

## 2. Configuración Óptima del SDK, GPU RTX y Sincronización Física

### 2.1 Auto-Activación de la GPU Dedicada (RTX 3050) Incluso en Ahorro de Batería

En laptops híbridas (**AMD Radeon integrada + NVIDIA GeForce RTX 3050 4 GB**), Windows suele asignar el índice `DXGI gpu_device_id = 0` a la integrada AMD cuando hay ahorro de batería. El módulo [`gpu_power_guard.py`](../../../../../Tools/kinect_stabilizer/gpu_power_guard.py) y [`AzureKinectBodyTracker.cs`](../../Scripts/Input/AzureKinectBodyTracker.cs) automatizan tres pasos al iniciar (sin requerir permisos de administrador):

1. Registran `python.exe` y el ejecutable de Unity en `HKCU\Software\Microsoft\DirectX\UserGpuPreferences` con `GpuPreference=2;` (Alto rendimiento forzado en DirectX 12).
2. Activan la bandera Optimus `SHIM_MCCOMPAT=0x800000001`.
3. Enumeran en vivo `IDXGIFactory1::EnumAdapters1` buscando `VendorId == 0x10DE` (NVIDIA) para entregar a `k4abt_tracker_configuration_t` el `gpu_device_id` exacto de la RTX 3050.

> **Nota para laptops ASUS (Armoury Crate / G-Helper):** deja el modo de GPU una sola vez en **Estándar (Standard)** en lugar de *Modo Eco*. El Modo Eco corta físicamente la energía del puerto PCIe (`Status: Unknown`); en modo Estándar la RTX 3050 duerme sola en bajo consumo (`P8`) y despierta automáticamente (`P0`) cada vez que inicias el proyecto, incluso desconectado del cargador.

### 2.2 Inicialización Óptima de `k4abt_tracker_configuration_t` y Selección de Backend GPU

- **Backends disponibles en `k4abt_tracker_processing_mode_t`:**
  - `K4ABT_TRACKER_PROCESSING_MODE_GPU_DIRECTML` (**Recomendado en Windows con RTX 3050 sin instalar CUDA**): aceleración nativa sobre DirectX 12 usando `directml.dll` incluido en el SDK (~8–14 ms/frame con modelo Lite).
  - `K4ABT_TRACKER_PROCESSING_MODE_GPU_CUDA` / `GPU_TENSORRT`: usan Tensor/CUDA cores directamente si CUDA 11.x + cuDNN 8.x (+ TensorRT 8.x) están instalados en `PATH`.
  - `K4ABT_TRACKER_PROCESSING_MODE_CPU`: respaldo de emergencia (~80–150 ms/frame).
- **Suavizado interno del SDK (`temporal_smoothing = 0.0f`):** se fija en `0.0` para que el filtro exponencial simple del SDK no acumule retardo sobre nuestro filtro adaptativo One-Euro / Holt.

#### Implementación de Referencia en C++ Nativo (Producción con RAII y Manejo de Errores)

```cpp
#include <k4a/k4a.h>
#include <k4abt.h>
#include <stdexcept>
#include <vector>
#include <cstdio>

struct KinectSession {
    k4a_device_t device = nullptr;
    k4abt_tracker_t tracker = nullptr;

    ~KinectSession() {
        if (tracker) {
            k4abt_tracker_shutdown(tracker);
            k4abt_tracker_destroy(tracker);
        }
        if (device) {
            k4a_device_stop_cameras(device);
            k4a_device_stop_imu(device);
            k4a_device_close(device);
        }
    }
};

void InitializeOptimalPipeline(KinectSession& outSession, int nvidiaDxgiId = 0) {
    if (k4a_device_get_installed_count() == 0) {
        throw std::runtime_error("No se detecto sensor Azure Kinect DK en puerto USB 3.0.");
    }
    if (K4A_FAILED(k4a_device_open(K4A_DEVICE_DEFAULT, &outSession.device))) {
        throw std::runtime_error("Fallo k4a_device_open.");
    }

    k4a_device_configuration_t devCfg = K4A_DEVICE_CONFIG_INIT_DISABLE_ALL;
    devCfg.depth_mode = K4A_DEPTH_MODE_NFOV_UNBINNED; // Rango optimo 0.5 - 3.5 m
    devCfg.color_resolution = K4A_COLOR_RESOLUTION_OFF;
    devCfg.camera_fps = K4A_FRAMES_PER_SECOND_30;
    devCfg.wired_sync_mode = K4A_WIRED_SYNC_MODE_STANDALONE;

    if (K4A_FAILED(k4a_device_start_cameras(outSession.device, &devCfg))) {
        throw std::runtime_error("Fallo k4a_device_start_cameras.");
    }
    if (K4A_FAILED(k4a_device_start_imu(outSession.device))) {
        throw std::runtime_error("Fallo k4a_device_start_imu.");
    }

    k4a_calibration_t calibration{};
    if (K4A_FAILED(k4a_device_get_calibration(
            outSession.device, devCfg.depth_mode, devCfg.color_resolution, &calibration))) {
        throw std::runtime_error("Fallo k4a_device_get_calibration.");
    }

    // Orden de fallback por hardware: TensorRT -> CUDA -> DirectML (dGPU) -> CPU
    const std::vector<std::pair<k4abt_tracker_processing_mode_t, int>> candidates = {
        {K4ABT_TRACKER_PROCESSING_MODE_GPU_TENSORRT, 0},
        {K4ABT_TRACKER_PROCESSING_MODE_GPU_CUDA, 0},
        {K4ABT_TRACKER_PROCESSING_MODE_GPU_DIRECTML, nvidiaDxgiId},
        {K4ABT_TRACKER_PROCESSING_MODE_CPU, 0}
    };

    for (const auto& [mode, gpuId] : candidates) {
        k4abt_tracker_configuration_t trackerCfg = K4ABT_TRACKER_CONFIG_DEFAULT;
        trackerCfg.sensor_orientation = K4ABT_SENSOR_ORIENTATION_DEFAULT;
        trackerCfg.processing_mode = mode;
        trackerCfg.gpu_device_id = gpuId;

        if (K4A_SUCCEEDED(k4abt_tracker_create(&calibration, trackerCfg, &outSession.tracker))) {
            // Desactivar suavizado interno para delegarlo al filtro One-Euro / Holt sin doble lag
            k4abt_tracker_set_temporal_smoothing(outSession.tracker, 0.0f);
            std::printf("[OK] Tracker inicializado en modo=%d, gpu_device_id=%d\n", (int)mode, gpuId);
            return;
        }
    }
    throw std::runtime_error("No fue posible crear k4abt_tracker_t en ningun backend.");
}
```

*(En Python, esta lógica está encapsulada lista para usar en [`Tools/kinect_stabilizer/tracker_configurator.py`](../../../../../Tools/kinect_stabilizer/tracker_configurator.py)).*

---

### 2.3 Detección y Estabilización del Plano de Suelo (IMU + RANSAC)

> **Aclaración técnica importante:** a diferencia de Kinect v2, `k4abt_tracker_configuration_t` **no incluye un campo nativo de plano de suelo**. En Azure Kinect DK la estabilización de piso se construye fusionando el acelerómetro del **IMU (`k4a_imu_sample_t`)** con la nube de puntos de profundidad.

1. **Vector normal gravitacional ($\mathbf{n}_{\text{up}}$):**
   - Los ejes del acelerómetro ($+X$ frente, $+Y$ izquierda, $+Z$ arriba) difieren de los de la cámara de profundidad ($+X$ derecha, $+Y$ **abajo**, $+Z$ frente, inclinada $6^\circ$).
   - Al arrancar en reposo, rotamos la aceleración medida $\mathbf{a}_{\text{imu}}$ con la matriz extrínseca de fábrica $R_{\text{accel}\to\text{depth}}$ (`calibration.extrinsics[K4A_CALIBRATION_TYPE_ACCEL][K4A_CALIBRATION_TYPE_DEPTH]`):
     $$\mathbf{n}_{\text{up}} = \operatorname{signo}(-y)\,\frac{R_{\text{accel}\to\text{depth}}\,\bar{\mathbf{a}}_{\text{imu}}}{\left\|R_{\text{accel}\to\text{depth}}\,\bar{\mathbf{a}}_{\text{imu}}\right\|_2}$$
2. **Altura del suelo por RANSAC guiado por gravedad:**
   - Con $\mathbf{n}_{\text{up}}$ conocido, el plano físico $\mathbf{n}_{\text{up}} \cdot \mathbf{p} + d = 0$ solo tiene **1 grado de libertad escalar** ($d = -\mathbf{n}_{\text{up}} \cdot \mathbf{p}_{\text{piso}}$, altura perpendicular de la lente sobre el piso).
   - Evaluamos RANSAC sobre la nube diezmada inferior ($\pm 18\text{ mm}$ de umbral de *inliers*) en $< 0.8\text{ ms}$, nivelando cualquier inclinación del trípode y evitando que `ANKLE_LEFT/RIGHT` y `FOOT_LEFT/RIGHT` atraviesen el suelo ($h(\mathbf{p}) = \mathbf{n}_{\text{up}}\cdot\mathbf{p} + d \ge 0$).
   - Implementado en [`Tools/kinect_stabilizer/floor_estimator.py`](../../../../../Tools/kinect_stabilizer/floor_estimator.py) y activable con `--enable-floor`.

---

### 2.4 Sincronización Física Maestro / Subordinado (Jack TRS 3.5 mm)

Para tu configuración actual de **1 solo sensor**, el sistema opera en `K4A_WIRED_SYNC_MODE_STANDALONE`. Si se amplía a múltiples sensores para eliminar auto-oclusiones:

1. **Cableado físico (Topología *Daisy-Chain* o Estrella):**
   - Conectar cable de audio **TRS de 3.5 mm** blindado ($< 10\text{ m}$) desde el puerto **`Sync Out`** del sensor **Maestro** hacia el puerto **`Sync In`** del **Subordinado 1** (y de `Sync Out` del Subordinado 1 a `Sync In` del Subordinado 2).
2. **Offset óptico anti-interferencia ToF ($\ge 160\ \mu\text{s}$):**
   - Dos cámaras disparando su láser de $940\text{ nm}$ en el mismo microsegundo se ciegan mutuamente. Como el pulso de exposición ToF dura $125\ \mu\text{s}$, cada subordinado $k \in \{1, 2, \dots\}$ debe desplazarse al menos **$160\ \mu\text{s}$**:
     $$\text{subordinate\_delay\_off\_master\_usec}_k = 160 \times k\ [\mu\text{s}]$$
   - A $30\text{ FPS}$ ($33\,333\ \mu\text{s}$ por cuadro) caben hasta 8 sensores sin solapamiento láser y con desfase temporal despreciable ($< 1.3\text{ ms}$).
3. **Orden obligatorio de encendido:**
   - Iniciar **primero todos los Subordinados** (quedan armados esperando el pulso eléctrico en `Sync In`) y **al final iniciar el Maestro**. Implementado en `configure_multi_camera_sync(...)` (`--sync-mode {standalone,master,subordinate} --subordinate-index k`).

---

## 3. Filtrado y Suavizado Matemático Articular

Implementado tanto en Python ([`joint_filters.py`](../../../../../Tools/kinect_stabilizer/joint_filters.py)) como en Unity C# ([`KinectJointFilterChain.cs`](../../Scripts/Input/KinectFilters/KinectJointFilterChain.cs)) siguiendo la cadena:

$$\text{Medida Cruda }\mathbf{x}_t \xrightarrow{\text{1. Confianza}} \mathbf{x}^{(c)}_t \xrightarrow{\text{2. Mediana Condicional}} \tilde{\mathbf{x}}_t \xrightarrow{\text{3. 1€ o Holt}} \hat{\mathbf{x}}_t$$

### 3.1 Filtro de Mediana Temporal Condicional (Hampel, ventana impar $w = 5$)
Para eliminar picos aislados por oclusión o rebote especular sin introducir el retardo fijo de $(w-1)/2 = 2$ frames ($\sim 66\text{ ms}$) de una mediana clásica durante golpes rápidos:
$$\mathbf{m}_t = \operatorname{mediana}\!\left(\mathbf{x}_{t-w+1}, \dots, \mathbf{x}_t\right), \qquad \tilde{\mathbf{x}}_t = \begin{cases} \mathbf{m}_t & \text{si } \|\mathbf{x}_t - \mathbf{m}_t\|_2 > \max\!\big(\tau_{\text{jump}},\, 3.5\cdot 1.4826\,\text{MAD}_t\big) \\[4pt] \mathbf{x}_t & \text{en movimiento continuo normal} \end{cases}$$
Con $\tau_{\text{jump}} = 0.18\text{ m}$, rechaza saltos espurios en 1 frame manteniendo **$0.0\text{ ms}$ de latencia extra** en puñetazos y patadas reales.

### 3.2 One-Euro Filter ($1€$) Adaptativo con $\Delta t$ Real del Sensor (Por Defecto)
Ajusta dinámicamente su frecuencia de corte $f_c(t)$ según la rapidez filtrada $|\hat{\dot{x}}_t|$ usando el `device_timestamp_usec` real ($\Delta t = t_k - t_{k-1}$):
$$\alpha(f_c) = \frac{1}{1 + \frac{1}{2\pi f_c \Delta t}}, \qquad \hat{\dot{x}}_t = \alpha(f_{c,d})\frac{\tilde{x}_t - \tilde{x}_{t-1}}{\Delta t} + \big(1 - \alpha(f_{c,d})\big)\hat{\dot{x}}_{t-1}$$
$$f_c(t) = f_{c,\min} + \beta\,\big|\hat{\dot{x}}_t\big|, \qquad \hat{x}_t = \alpha\!\big(f_c(t)\big)\tilde{x}_t + \Big(1 - \alpha\!\big(f_c(t)\big)\Big)\hat{x}_{t-1}$$
Parámetros calibrados en paridad exacta con el entrenamiento del clasificador ML: $f_{c,\min} = 1.0\text{ Hz}$, $\beta = 0.007$, $f_{c,d} = 1.0\text{ Hz}$.

### 3.3 Suavizado Exponencial Doble de Holt (Alternativa con Predicción Lineal)
*(Nota: se emplea **Holt doble** y no Holt-Winters triple porque los golpes de combate son transitorios aperiódicos sin componente estacional fija).*
$$s_t = \alpha\,\tilde{x}_t + (1 - \alpha)(s_{t-1} + b_{t-1}), \qquad b_t = \beta_{\text{H}}(s_t - s_{t-1}) + (1 - \beta_{\text{H}})b_{t-1}, \qquad \hat{x}_{t+h} = s_t + h\,b_t$$
Con $\alpha = 0.38$, $\beta_{\text{H}} = 0.12$, $h = 0.20$ y límite de paso $\|b_t\| \le 0.12\text{ m}$ para impedir sobreimpulso (*overshoot*) al frenar un golpe. Activación por CLI: `--filter holt`.

---

## 4. Checklist de Mantenimiento y Versiones Compatibles

Ejecuta en cualquier momento el auditor automático incluido en el repositorio:

```powershell
python Tools/kinect_stabilizer/check_maintenance.py
```

### Matriz Oficial de Compatibilidad

| Componente | Versión Oficial Compatible | Estado Verificado en el Equipo de Desarrollo |
| :--- | :--- | :--- |
| **Azure Kinect Sensor SDK (`k4a.dll`)** | `v1.4.1` o `v1.4.2` | `v1.4.1.3` instalada y operativa |
| **Body Tracking SDK (`k4abt.dll`)** | `v1.1.2` (ONNX Runtime integrado) | `v1.1.2.0` instalada y operativa |
| **Pesos DNN (`op11.onnx`)** | `dnn_model_2_0_lite_op11.onnx` / `dnn_model_2_0_op11.onnx` | Ambos presentes (`lite` por defecto) |
| **Firmware del Sensor USB 3.0** | RGB $\ge 1.6.110$, Depth $\ge 1.6.79$ | Verificar con `AzureKinectFirmwareTool.exe -q` al conectar |
| **Driver NVIDIA (RTX Serie 30)** | $\ge 472.56$ (estable con ONNX Runtime) | `621.01` en **RTX 3050 Laptop (4096 MiB)** |
| **Backend Windows DirectML** | `directml.dll` v1.8+ (incluido en BT SDK 1.1.2) | **Activo por defecto en RTX 3050 (sin descargas extra)** |
| **Backend Opcional CUDA / TensorRT** | **CUDA 11.4** (`cudart64_110.dll`) + **cuDNN 8.2.x** (`cudnn64_8.dll`) + **TensorRT 8.2.x** (`nvinfer.dll`) | Opcional (solo necesario si se fuerza `--backend cuda` o `tensorrt`) |
| **Puerto Físico USB** | Controlador USB 3.0 Gen 1 dedicado + fuente DC externa de $5\text{ V}$ | Requerido siempre para alimentar el emisor láser ToF |

### Comandos Rápidos de Uso Diario

```powershell
# 1. Iniciar detector en vivo (auto-selecciona RTX 3050 + Mediana w=5 + One-Euro + hilo asíncrono UDP 5005)
python Tools/test_live_kinect_classifier.py

# 2. Probar con modelo neuronal completo (máxima precisión en los 4 GB de la RTX 3050) y plano de suelo IMU+RANSAC
python Tools/test_live_kinect_classifier.py --dnn-model default --enable-floor

# 3. Cambiar suavizador a Holt Exponencial Doble
python Tools/test_live_kinect_classifier.py --filter holt

# 4. Ejecutar suite de pruebas unitarias de filtros matemáticos y paridad ML
python -m unittest discover -s Tools/tests -p "test_*.py" -v
```
