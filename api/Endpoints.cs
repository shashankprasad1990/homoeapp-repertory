namespace Repertory.Api;

public static class Endpoints
{
    public static void MapRepertory(this RouteGroupBuilder api)
    {
        api.MapGet("/books", (RepertoryStore s, CancellationToken ct) => s.Books(ct))
            .Produces<List<Book>>();

        api.MapGet("/books/{book}/chapters", async (string book, RepertoryStore s, CancellationToken ct) =>
            await s.Chapters(book, ct) is { Count: > 0 } c ? Results.Ok(c) : Results.NotFound())
            .Produces<List<Chapter>>();

        api.MapGet("/rubrics/search", async (RepertoryStore s, CancellationToken ct,
            string? q, string? book, int? chapterId, int page = 1, int pageSize = 20) =>
        {
            if (BadQuery(q) is { } error) return error;
            if (chapterId is not null && book is null) return Invalid("chapterId", "chapterId needs book.");
            if (page is < 1 or > 1000) return Invalid("page", "Use 1 to 1000.");
            if (pageSize is < 1 or > 100) return Invalid("pageSize", "Use 1 to 100.");
            return Results.Ok(await s.SearchRubrics(q!.Trim(), book, chapterId, page, pageSize, ct));
        })
            .Produces<Page<RubricSummary>>();

        api.MapGet("/rubrics/{book}/{id:int}", async (string book, int id, RepertoryStore s, CancellationToken ct) =>
            await s.Rubric(book, id, ct) is { } r ? Results.Ok(r) : Results.NotFound())
            .Produces<RubricDetail>();

        api.MapGet("/remedies/search", async (RepertoryStore s, CancellationToken ct, string? q) =>
            BadQuery(q) is { } error ? error : Results.Ok(await s.SearchRemedies(q!.Trim(), ct)))
            .Produces<List<RemedySummary>>();

        api.MapGet("/remedies/{id:int}", async (int id, RepertoryStore s, CancellationToken ct) =>
            await s.Remedy(id, ct) is { } r ? Results.Ok(r) : Results.NotFound())
            .Produces<RemedyDetail>();

        api.MapPost("/repertorize", async (RepertorizeRequest body, RepertoryStore s, CancellationToken ct) =>
        {
            var items = body.Rubrics;
            if (items is not { Length: > 0 and <= 50 }) return Invalid("rubrics", "Send 1 to 50 rubrics.");
            if (items.Any(i => i is null || string.IsNullOrWhiteSpace(i.Book) || i.Weight is < 1 or > 4))
                return Invalid("rubrics", "Each rubric needs a book and a weight from 1 to 4.");
            if (items.DistinctBy(i => (i.Book, i.RubricId)).Count() != items.Length)
                return Invalid("rubrics", "The same rubric appears twice.");
            if (body.Limit is < 1 or > 100) return Invalid("limit", "Use 1 to 100.");
            return await s.Repertorize(items, body.Limit ?? 30, ct) is { } result
                ? Results.Ok(result)
                : Invalid("rubrics", "One or more rubrics do not exist.");
        })
            .Produces<RepertorizeResult>();

        api.MapGet("/attribution", (RepertoryStore s, CancellationToken ct) => s.Attribution(ct))
            .Produces<Attribution>();
    }

    private static IResult? BadQuery(string? q) =>
        q?.Trim().Length is >= 2 and <= 100 ? null : Invalid("q", "Use 2 to 100 characters.");

    private static IResult Invalid(string field, string message) =>
        Results.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] });
}
