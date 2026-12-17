using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace ControlDeck.Integrations.Audio;

internal static class AppVolume
{
    internal static bool VisitSessions(HashSet<uint> ids, Action<SimpleAudioVolume> visit)
    {
        if (ids.Count == 0) return false;
        var found = false;
        using var enumerator = new MMDeviceEnumerator();
        foreach (var endpoint in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
        {
            using (endpoint)
            {
                var sessions = endpoint.AudioSessionManager.Sessions;
                for (var index = 0; index < sessions.Count; index++)
                {
                    using var session = sessions[index];
                    if (session.State == AudioSessionState.AudioSessionStateExpired || !ids.Contains(session.GetProcessID)) continue;
                    using var volume = session.SimpleAudioVolume;
                    visit(volume);
                    found = true;
                }
            }
        }
        return found;
    }
}
