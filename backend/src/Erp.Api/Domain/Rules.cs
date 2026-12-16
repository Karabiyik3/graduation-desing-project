namespace Erp.Api.Domain;

public sealed class DomainException(int status, string code, string message) : Exception(message)
{
    public int Status { get; } = status;
    public string Code { get; } = code;
}

public static class Rules
{
    public static void Require(bool valid, string code, string message, int status = 422)
    {
        if (!valid) throw new DomainException(status, code, message);
    }

    public static T Found<T>(T? value) where T : class => value ?? throw new DomainException(404, "not_found", "The record was not found.");
    public static string Text(string? value, int max = 120)
    {
        Require(!string.IsNullOrWhiteSpace(value) && value.Length <= max, "invalid_text", $"A value of 1 to {max} characters is required.");
        return value!.Trim();
    }
    public static string? OptionalText(string? value, int max = 160)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        Require(value.Trim().Length <= max, "invalid_text", $"Use at most {max} characters.");
        return value.Trim();
    }
    public static decimal Money(decimal amount) => decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
    public static void Precision(decimal value, int places = 4) => Require(decimal.Round(value, places) == value && value > -100_000_000_000m && value < 100_000_000_000m, "invalid_precision", "Value exceeds the supported precision or range.");
    public static void Positive(decimal value) { Precision(value); Require(value > 0, "positive_required", "Quantity must be positive."); }
    public static void Nonnegative(decimal value) { Precision(value); Require(value >= 0, "nonnegative_required", "Value cannot be negative."); }
    public static void Version(long current, long? expected) => Require(expected == current, "stale_version", "The record changed. Reload it and retry.", 409);
    public static void Items<T>(T[]? values) => Require(values is { Length: > 0 and <= 100 }, "invalid_lines", "Between 1 and 100 lines are required.");
    public static void Distinct<T>(IEnumerable<T> values) => Require(values.Distinct().Count() == values.Count(), "duplicate_lines", "Duplicate lines are not allowed.");
    public static decimal IssueValue(decimal quantity, decimal available, decimal value)
    {
        Positive(quantity);
        Require(available >= quantity, "insufficient_stock", "Available stock is insufficient.", 409);
        return quantity == available ? value : Money(value * quantity / available);
    }
    public static (decimal Net, decimal Tax) LineTotal(decimal quantity, decimal price, decimal taxRate)
    {
        Positive(quantity); Nonnegative(price); Precision(taxRate, 6);
        Require(taxRate is >= 0 and <= 1, "invalid_tax_rate", "Demo tax rate must be between zero and one.");
        var net = Money(quantity * price);
        return (net, Money(net * taxRate));
    }
    public static decimal WorkingDays(DateOnly start, DateOnly end)
    {
        Require(start.Year is >= 2000 and <= 2200 && end >= start && end.Year == start.Year && end.DayNumber - start.DayNumber < 367, "invalid_leave_dates", "Use ordered dates within one demo calendar year (2000-2200).");
        var days = 0;
        for (var day = start; day <= end; day = day.AddDays(1))
            if (Holidays.IsWorkingDay(day)) days++;
        Require(days > 0, "no_working_days", "The interval must contain a working day (weekends and public holidays are excluded).");
        return days;
    }
    public static void Period(DateTimeOffset start, DateTimeOffset end) => Require(start < end && start.Offset == TimeSpan.Zero && end.Offset == TimeSpan.Zero, "invalid_interval", "Use an ordered UTC interval.");
    public static void ExactlyOne(params Guid?[] ids) => Require(ids.Count(x => x.HasValue && x.Value != Guid.Empty) == 1, "invalid_target", "Exactly one target is required.");
}
