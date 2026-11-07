namespace YusufErp.Contracts.Common;

public sealed record PageResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long TotalCount,
    DateTimeOffset QueriedAtUtc);
