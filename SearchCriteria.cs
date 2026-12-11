namespace VafraChessDB;

internal sealed class SearchCriteria
{
    public string? Surname { get; init; }
    public string? Name { get; init; }

    public string? WhiteSurname { get; init; }
    public string? WhiteName { get; init; }

    public string? BlackSurname { get; init; }
    public string? BlackName { get; init; }

    public int? Year { get; init; }

    public string? Event { get; init; }

    public bool HasCriteria =>
        Surname is not null ||
        Name is not null ||
        WhiteSurname is not null ||
        WhiteName is not null ||
        BlackSurname is not null ||
        BlackName is not null ||
        Year.HasValue ||
        Event is not null;
}
