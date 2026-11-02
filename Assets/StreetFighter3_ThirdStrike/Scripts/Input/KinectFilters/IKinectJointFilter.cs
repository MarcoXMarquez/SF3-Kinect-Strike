using UnityEngine;

/// <summary>
/// Contrato desacoplado para filtrado y estabilización matemática de articulaciones 3D
/// provenientes de sensores Time-of-Flight (Azure Kinect DK).
/// </summary>
public interface IKinectJointFilter
{
    /// <summary>
    /// Filtra una articulación 3D en espacio métrico empleando su nivel de confianza óptica
    /// y la marca de tiempo real del dispositivo (segundos).
    /// </summary>
    /// <param name="jointIndex">Índice de articulación (0..31 en k4abt).</param>
    /// <param name="rawPositionMeters">Posición cruda en metros.</param>
    /// <param name="confidenceLevel">Nivel de confianza (0=None, 1=Low, 2=Medium, 3=High).</param>
    /// <param name="timestampSec">Timestamp monotónico del frame en segundos.</param>
    /// <returns>Posición 3D estabilizada libre de outliers y jitter de alta frecuencia.</returns>
    Vector3 FilterJoint(int jointIndex, Vector3 rawPositionMeters, int confidenceLevel, double timestampSec);

    /// <summary>
    /// Reinicia el historial temporal (ej. al cambiar de body_id o perder el rastreo).
    /// </summary>
    void ResetFilter();
}
