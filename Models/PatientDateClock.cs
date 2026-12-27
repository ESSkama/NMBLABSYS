namespace NMHL.Models;
// Calendar-day comparisons use South African time consistently across patient pages.
public static class PatientDateClock
{
    public static DateTime Today => DateTime.UtcNow.AddHours(2).Date;
}
