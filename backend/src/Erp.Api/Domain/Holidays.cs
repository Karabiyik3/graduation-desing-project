namespace Erp.Api.Domain;

/// <summary>Official public holidays in Türkiye. Half-day eves count as working days. Religious holiday dates are those announced for each year.</summary>
public static class Holidays
{
    private static readonly HashSet<DateOnly> Days = new[]
    {
        "2025-01-01", "2025-03-30", "2025-03-31", "2025-04-01", "2025-04-23", "2025-05-01", "2025-05-19", "2025-06-06", "2025-06-07", "2025-06-08", "2025-06-09",
        "2025-07-15", "2025-08-30", "2025-10-29",
        "2026-01-01", "2026-03-20", "2026-03-21", "2026-03-22", "2026-04-23", "2026-05-01", "2026-05-19", "2026-05-27", "2026-05-28", "2026-05-29", "2026-05-30",
        "2026-07-15", "2026-08-30", "2026-10-29",
        "2027-01-01", "2027-03-09", "2027-03-10", "2027-03-11", "2027-04-23", "2027-05-01", "2027-05-16", "2027-05-17", "2027-05-18", "2027-05-19",
        "2027-07-15", "2027-08-30", "2027-10-29",
    }.Select(DateOnly.Parse).ToHashSet();

    public static bool IsHoliday(DateOnly day) => Days.Contains(day);

    public static bool IsWorkingDay(DateOnly day) => day.DayOfWeek is not DayOfWeek.Saturday and not DayOfWeek.Sunday && !IsHoliday(day);
}
