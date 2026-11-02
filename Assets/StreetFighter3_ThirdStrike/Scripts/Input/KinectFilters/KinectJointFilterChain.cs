using System;
using UnityEngine;

/// <summary>
/// Algoritmo primario de suavizado continuo de baja latencia tras el rechazo de outliers.
/// </summary>
public enum KinectSmootherMode
{
    OneEuro = 0,
    HoltDoubleExponential = 1,
    None = 2
}

/// <summary>
/// Cadena matemática de estabilización articular 3D libre de asignaciones de memoria (Zero-GC en Update):
/// 1. Compuerta de Confianza: congela o atenúa articulaciones ocluidas (None=0 / Low=1).
/// 2. Filtro de Mediana Temporal Condicional (Hampel, ventana impar w=3..7): elimina saltos/outliers ToF
///    sin añadir retardo de grupo durante golpes rápidos reales.
/// 3. Filtro One-Euro (1€) adaptativo a la velocidad o Suavizado Exponencial Doble de Holt.
/// </summary>
public class KinectJointFilterChain : MonoBehaviour, IKinectJointFilter
{
    public const int MaxJointCount = 32;
    private const int MaxMedianWindow = 7;

    [Header("1. Compuerta de Confianza (Oclusiones)")]
    [SerializeField] private bool enableConfidenceGate = true;
    [SerializeField, Range(1, 12)] private int maxLowConfidenceHoldFrames = 5;
    [SerializeField, Range(0.05f, 0.8f)] private float lowConfidenceBlendAlpha = 0.22f;

    [Header("2. Filtro de Mediana Temporal (Anti-Outliers ToF)")]
    [SerializeField] private bool enableTemporalMedian = true;
    [SerializeField, Range(3, 7)] private int medianWindowSize = 5;
    [Tooltip("Si está activo, solo reemplaza la muestra cuando el salto supera el umbral (0 ms de lag en golpes reales).")]
    [SerializeField] private bool conditionalJumpMedian = true;
    [SerializeField, Range(0.10f, 0.70f)] private float outlierJumpThresholdMeters = 0.35f;

    [Header("3. Suavizado de Jitter de Baja Latencia")]
    [SerializeField] private KinectSmootherMode smootherMode = KinectSmootherMode.OneEuro;

    [Header("Parámetros One-Euro Filter (1€ en metros)")]
    [SerializeField, Range(0.1f, 5.0f)] private float oneEuroMinCutoff = 1.35f;
    [SerializeField, Range(0.0f, 8.0f)] private float oneEuroBeta = 2.2f;
    [SerializeField, Range(0.1f, 5.0f)] private float oneEuroDerivativeCutoff = 1.0f;

    [Header("Parámetros Holt Exponencial Doble")]
    [SerializeField, Range(0.05f, 0.95f)] private float holtAlpha = 0.38f;
    [SerializeField, Range(0.01f, 0.80f)] private float holtBeta = 0.12f;
    [SerializeField, Range(0.0f, 1.5f)] private float holtPredictionSteps = 0.20f;
    [SerializeField, Range(0.02f, 0.30f)] private float holtMaxTrendStepMeters = 0.12f;

    // Buffers pre-alojados por articulación (cero allocaciones de GC por frame)
    private bool[] isJointInitialized;
    private Vector3[] lastValidPos;
    private int[] lowConfHoldCount;

    private Vector3[] medianHistory; // Aplanado: [jointIndex * MaxMedianWindow + slot]
    private int[] medianCount;
    private int[] medianCursor;
    private float[] scratchAxisX;
    private float[] scratchAxisY;
    private float[] scratchAxisZ;

    private Vector3[] prevRawOneEuro;
    private Vector3[] prevFilteredOneEuro;
    private Vector3[] prevDerivOneEuro;
    private double[] lastTimestampSec;

    private Vector3[] holtLevel;
    private Vector3[] holtTrend;

    private int totalOutliersRejected;
    public int TotalOutliersRejected => totalOutliersRejected;

    private void Awake()
    {
        EnsureBuffersAllocated();
    }

    private void EnsureBuffersAllocated()
    {
        if (isJointInitialized != null) return;

        isJointInitialized = new bool[MaxJointCount];
        lastValidPos = new Vector3[MaxJointCount];
        lowConfHoldCount = new int[MaxJointCount];

        medianHistory = new Vector3[MaxJointCount * MaxMedianWindow];
        medianCount = new int[MaxJointCount];
        medianCursor = new int[MaxJointCount];
        scratchAxisX = new float[MaxMedianWindow];
        scratchAxisY = new float[MaxMedianWindow];
        scratchAxisZ = new float[MaxMedianWindow];

        prevRawOneEuro = new Vector3[MaxJointCount];
        prevFilteredOneEuro = new Vector3[MaxJointCount];
        prevDerivOneEuro = new Vector3[MaxJointCount];
        lastTimestampSec = new double[MaxJointCount];

        holtLevel = new Vector3[MaxJointCount];
        holtTrend = new Vector3[MaxJointCount];
    }

    public void ResetFilter()
    {
        EnsureBuffersAllocated();
        Array.Clear(isJointInitialized, 0, MaxJointCount);
        Array.Clear(lowConfHoldCount, 0, MaxJointCount);
        Array.Clear(medianCount, 0, MaxJointCount);
        Array.Clear(medianCursor, 0, MaxJointCount);
    }

    public Vector3 FilterJoint(int jointIndex, Vector3 rawPositionMeters, int confidenceLevel, double timestampSec)
    {
        EnsureBuffersAllocated();
        if ((uint)jointIndex >= MaxJointCount)
        {
            return rawPositionMeters;
        }

        int win = medianWindowSize;
        if (win < 3) win = 3;
        if (win > MaxMedianWindow) win = MaxMedianWindow;
        if ((win & 1) == 0) win--;

        if (!isJointInitialized[jointIndex])
        {
            isJointInitialized[jointIndex] = true;
            lastValidPos[jointIndex] = rawPositionMeters;
            lowConfHoldCount[jointIndex] = 0;

            int baseIdx = jointIndex * MaxMedianWindow;
            for (int i = 0; i < win; i++)
            {
                medianHistory[baseIdx + i] = rawPositionMeters;
            }
            medianCount[jointIndex] = 1;
            medianCursor[jointIndex] = 1 % win;

            prevRawOneEuro[jointIndex] = rawPositionMeters;
            prevFilteredOneEuro[jointIndex] = rawPositionMeters;
            prevDerivOneEuro[jointIndex] = Vector3.zero;
            lastTimestampSec[jointIndex] = timestampSec;

            holtLevel[jointIndex] = rawPositionMeters;
            holtTrend[jointIndex] = Vector3.zero;
            return rawPositionMeters;
        }

        Vector3 sample = rawPositionMeters;

        // 1. Compuerta de confianza contra oclusiones (0 = None, 1 = Low, 2 = Medium, 3 = High)
        if (enableConfidenceGate)
        {
            if (confidenceLevel >= 2)
            {
                lowConfHoldCount[jointIndex] = 0;
            }
            else
            {
                int hold = ++lowConfHoldCount[jointIndex];
                Vector3 prev = lastValidPos[jointIndex];
                if (hold <= maxLowConfidenceHoldFrames)
                {
                    sample = (confidenceLevel <= 0)
                        ? prev
                        : Vector3.Lerp(prev, sample, lowConfidenceBlendAlpha);
                }
                else
                {
                    float relaxAlpha = Mathf.Min(0.65f, Mathf.Max(0.50f, lowConfidenceBlendAlpha * 2.2f));
                    sample = Vector3.Lerp(prev, sample, relaxAlpha);
                }
            }
            lastValidPos[jointIndex] = sample;
        }

        // 2. Filtro de Mediana Temporal Condicional (ventana impar w)
        if (enableTemporalMedian)
        {
            int baseIdx = jointIndex * MaxMedianWindow;
            int cursor = medianCursor[jointIndex] % win;
            medianHistory[baseIdx + cursor] = sample;
            medianCursor[jointIndex] = (cursor + 1) % win;
            int count = medianCount[jointIndex];
            if (count < win)
            {
                count++;
                medianCount[jointIndex] = count;
            }

            if (count >= 3)
            {
                for (int i = 0; i < count; i++)
                {
                    Vector3 v = medianHistory[baseIdx + i];
                    scratchAxisX[i] = v.x;
                    scratchAxisY[i] = v.y;
                    scratchAxisZ[i] = v.z;
                }
                Array.Sort(scratchAxisX, 0, count);
                Array.Sort(scratchAxisY, 0, count);
                Array.Sort(scratchAxisZ, 0, count);
                int mid = count >> 1;
                Vector3 med = new Vector3(scratchAxisX[mid], scratchAxisY[mid], scratchAxisZ[mid]);

                if (!conditionalJumpMedian)
                {
                    sample = med;
                }
                else
                {
                    // En k4abt v1.1 la confianza máxima emitida es Medium (2); <= Low (1) es degradada
                    float thresh = (confidenceLevel <= 1)
                        ? outlierJumpThresholdMeters * 0.60f
                        : outlierJumpThresholdMeters;
                    float distSq = (sample - med).sqrMagnitude;
                    if (distSq > thresh * thresh)
                    {
                        sample = med;
                        // No sobrescribir medianHistory con med: conservar observaciones crudas rechaza
                        // hasta (w-1)/2 picos ToF seguidos y evita bloqueo ante movimiento rápido real.
                        totalOutliersRejected++;
                    }
                }
            }
        }

        // 3. Suavizado continuo de baja latencia
        if (smootherMode == KinectSmootherMode.OneEuro)
        {
            double rawDt = timestampSec - lastTimestampSec[jointIndex];
            float dt = (rawDt > 1e-5 && rawDt < 0.25) ? (float)rawDt : (1f / 30f);
            if (dt < (1f / 240f)) dt = 1f / 240f;
            lastTimestampSec[jointIndex] = timestampSec;

            float tauD = 1f / (2f * Mathf.PI * Mathf.Max(1e-4f, oneEuroDerivativeCutoff));
            float alphaD = 1f / (1f + tauD / dt);

            Vector3 dx = (sample - prevRawOneEuro[jointIndex]) / dt;
            Vector3 d = Vector3.Lerp(prevDerivOneEuro[jointIndex], dx, alphaD);
            prevDerivOneEuro[jointIndex] = d;

            Vector3 prevFilt = prevFilteredOneEuro[jointIndex];
            Vector3 filtered = new Vector3(
                FilterOneEuroAxis(sample.x, prevFilt.x, Mathf.Abs(d.x), dt),
                FilterOneEuroAxis(sample.y, prevFilt.y, Mathf.Abs(d.y), dt),
                FilterOneEuroAxis(sample.z, prevFilt.z, Mathf.Abs(d.z), dt)
            );

            prevRawOneEuro[jointIndex] = sample;
            prevFilteredOneEuro[jointIndex] = filtered;
            return filtered;
        }

        if (smootherMode == KinectSmootherMode.HoltDoubleExponential)
        {
            Vector3 prevS = holtLevel[jointIndex];
            Vector3 prevB = holtTrend[jointIndex];

            Vector3 newS = holtAlpha * sample + (1f - holtAlpha) * (prevS + prevB);
            Vector3 newB = holtBeta * (newS - prevS) + (1f - holtBeta) * prevB;

            float trendMag = newB.magnitude;
            if (trendMag > holtMaxTrendStepMeters)
            {
                newB *= (holtMaxTrendStepMeters / trendMag);
            }

            holtLevel[jointIndex] = newS;
            holtTrend[jointIndex] = newB;
            return newS + holtPredictionSteps * newB;
        }

        return sample;
    }

    private float FilterOneEuroAxis(float x, float prevFiltered, float absDerivative, float dt)
    {
        float cutoff = Mathf.Max(1e-4f, oneEuroMinCutoff + oneEuroBeta * absDerivative);
        float tau = 1f / (2f * Mathf.PI * cutoff);
        float alpha = 1f / (1f + tau / dt);
        return prevFiltered + alpha * (x - prevFiltered);
    }
}
