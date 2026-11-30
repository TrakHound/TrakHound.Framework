using System;

namespace UserPackageId.Data
{
    /// <summary>
    /// How the pages show a call: waiting is a warning (someone needs help), and an alarm once it has waited too long for a responder
    /// </summary>
    public static class AndonDisplay
    {
        public static readonly TimeSpan AlarmAfter = TimeSpan.FromMinutes(10);

        public static string StatusClass(AndonCall call)
        {
            if (!call.IsOpen) return "th-status-offline";
            if (call.Acknowledged != null) return "th-status-idle";
            if (call.Wait >= AlarmAfter) return "th-status-alarm";
            return "th-status-warning";
        }

        public static string State(AndonCall call)
        {
            if (!call.IsOpen) return "Closed";
            if (call.Acknowledged != null) return $"{call.AcknowledgedBy ?? "Someone"} responding";
            return "Waiting";
        }

        public static string Minutes(TimeSpan time) => time < TimeSpan.FromMinutes(1) ? "under 1 min" : $"{time.TotalMinutes:0} min";
    }
}
