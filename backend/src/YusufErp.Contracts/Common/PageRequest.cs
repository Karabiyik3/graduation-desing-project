namespace YusufErp.Contracts.Common;

public sealed record PageRequest(int Page = 1, int PageSize = 20)
{
    public const int MaximumPageSize = 100;

    public IReadOnlyDictionary<string, string[]> Validate()
    {
        var errors = new Dictionary<string, string[]>();
        if (Page < 1)
            errors[nameof(Page)] = ["Page must be at least 1."];
        if (PageSize is < 1 or > MaximumPageSize)
            errors[nameof(PageSize)] = [$"PageSize must be between 1 and {MaximumPageSize}."];
        if (Page > 0 && PageSize > 0 && (long)(Page - 1) * PageSize > int.MaxValue)
            errors[nameof(Page)] = ["The requested page is outside the supported range."];
        return errors;
    }

    public int GetOffset()
    {
        if (Validate().Count > 0)
            throw new ArgumentOutOfRangeException(nameof(Page), "Pagination is invalid.");
        return checked((Page - 1) * PageSize);
    }
}
