using System;

namespace UserPackageId.Data
{
    /// <summary>
    /// How the pages show a request's priority, status and age
    /// </summary>
    public static class RequestDisplay
    {
        public static string Priority(Priority priority) => priority == Data.Priority.MachineDown ? "Machine down" : priority.ToString();

        public static string PriorityClass(Priority priority) => priority switch
        {
            Data.Priority.MachineDown => "th-status-alarm",
            Data.Priority.High => "th-status-warning",
            Data.Priority.Normal => "th-status-idle",
            _ => "th-status-offline"
        };

        public static string Status(RequestStatus status) => status == RequestStatus.InProgress ? "In progress" : status.ToString();

        public static string StatusClass(RequestStatus status) => status switch
        {
            RequestStatus.Open => "th-status-warning",
            RequestStatus.InProgress => "th-status-idle",
            _ => "th-status-running"
        };

        public static string Age(DateTime time)
        {
            var age = DateTime.Now - time;
            if (age < TimeSpan.FromHours(1)) return $"{Math.Max(1, age.TotalMinutes):0} min";
            if (age < TimeSpan.FromDays(1)) return $"{age.TotalHours:0} h";
            return $"{age.TotalDays:0} days";
        }
    }
}
