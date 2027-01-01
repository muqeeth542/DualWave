namespace DualWave.App;

public enum RecoveryStep { Wait, Resume, Cancel }

// A ticket exists only after an explicitly started session loses an endpoint.
// Expiry and default changes invalidate it even when both devices later become available.
public sealed record Recovery(string A, string B, long Deadline)
{
    public RecoveryStep Check(List<Endpoint> list, long now)
    {
        if (now >= Deadline || string.Equals(A, B, StringComparison.OrdinalIgnoreCase)) return RecoveryStep.Cancel;
        var source = list.FirstOrDefault(d => d.Id == A);
        if (source == null) return RecoveryStep.Wait;
        if (!source.IsDefault) return RecoveryStep.Cancel;
        return Devices.RouteAvailable(list, A, B) ? RecoveryStep.Resume : RecoveryStep.Wait;
    }
}
