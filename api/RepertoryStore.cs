using Npgsql;

namespace Repertory.Api;

public sealed class RepertoryStore(NpgsqlDataSource db)
{
    public Task<List<Book>> Books(CancellationToken ct) => Query(
        "SELECT abbrev,title,display_title,language,author,year,publisher,license FROM repertory.book ORDER BY abbrev",
        r => new Book(r.GetString(0), r.GetString(1), Str(r, 2), r.GetString(3), Str(r, 4), Int(r, 5), Str(r, 6), Str(r, 7)), ct);

    public Task<List<Chapter>> Chapters(string book, CancellationToken ct) => Query(
        "SELECT id,name FROM repertory.chapter WHERE book=$1 ORDER BY name",
        r => new Chapter(r.GetInt32(0), r.GetString(1)), ct, book);

    public async Task<Page<RubricSummary>> SearchRubrics(string q, string? book, int? chapterId, int page, int size, CancellationToken ct)
    {
        // One branch per language so both can use the GIN index.
        const string filter = """
            FROM repertory.rubric r,
                 websearch_to_tsquery('english', $1) en, websearch_to_tsquery('german', $1) de
            WHERE ((r.tsv @@ en AND r.book <> 'kent-de') OR (r.tsv @@ de AND r.book = 'kent-de'))
              AND ($2::text IS NULL OR r.book = $2) AND ($3::int IS NULL OR r.chapter_id = $3)
            """;
        var total = await Query("SELECT count(*) " + filter, r => r.GetInt64(0), ct, q, book, chapterId);
        var items = await Query($"""
            SELECT r.book,r.id,r.chapter_id,r.full_path,r.remedy_count {filter}
            ORDER BY ts_rank(r.tsv, CASE WHEN r.book = 'kent-de' THEN de ELSE en END, 1) DESC,
                     length(r.full_path), r.book, r.id
            LIMIT $4 OFFSET $5
            """,
            r => new RubricSummary(r.GetString(0), r.GetInt32(1), r.GetInt32(2), r.GetString(3), r.GetInt32(4)),
            ct, q, book, chapterId, size, (page - 1) * size);
        return new(items, page, size, total[0]);
    }

    public async Task<RubricDetail?> Rubric(string book, int id, CancellationToken ct)
    {
        var head = await Query(
            "SELECT chapter_id,text,full_path,note FROM repertory.rubric WHERE book=$1 AND id=$2",
            r => (Chapter: r.GetInt32(0), Text: r.GetString(1), Path: r.GetString(2), Note: Str(r, 3)), ct, book, id);
        if (head.Count == 0) return null;

        var crumbs = await Query("""
            WITH RECURSIVE up AS (
                SELECT id,parent_id,text,0 AS level FROM repertory.rubric WHERE book=$1 AND id=$2
              UNION ALL
                SELECT p.id,p.parent_id,p.text,up.level+1 FROM up
                JOIN repertory.rubric p ON p.book=$1 AND p.id=up.parent_id WHERE up.level < 20)
            SELECT id,text FROM up ORDER BY level DESC
            """, r => new Crumb(r.GetInt32(0), r.GetString(1)), ct, book, id);
        var children = await Query(
            "SELECT id,text,remedy_count FROM repertory.rubric WHERE book=$1 AND parent_id=$2 ORDER BY text,id",
            r => new RubricChild(r.GetInt32(0), r.GetString(1), r.GetInt32(2)), ct, book, id);
        var remedies = await Query("""
            SELECT m.id,m.abbrev,m.name,rr.grade FROM repertory.rubric_remedy rr
            JOIN repertory.remedy m ON m.id=rr.remedy_id
            WHERE rr.book=$1 AND rr.rubric_id=$2 ORDER BY rr.grade DESC, m.abbrev
            """, r => new GradedRemedy(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetInt16(3)), ct, book, id);

        var h = head[0];
        return new(book, id, h.Chapter, h.Text, h.Path, h.Note, crumbs, children, remedies);
    }

    public Task<List<RemedySummary>> SearchRemedies(string q, CancellationToken ct)
    {
        var like = q.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
        return Query("""
            SELECT id,abbrev,name,alt_names FROM repertory.remedy
            WHERE name ILIKE $1 OR abbrev ILIKE $1
               OR EXISTS (SELECT 1 FROM unnest(alt_names) a WHERE a ILIKE $1)
            ORDER BY (abbrev ILIKE $2 OR name ILIKE $2) DESC, name LIMIT 30
            """,
            r => new RemedySummary(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetFieldValue<string[]>(3)),
            ct, $"%{like}%", $"{like}%");
    }

    public async Task<RemedyDetail?> Remedy(int id, CancellationToken ct)
    {
        var head = await Query("SELECT abbrev,name,alt_names FROM repertory.remedy WHERE id=$1",
            r => (Abbrev: r.GetString(0), Name: r.GetString(1), Alt: r.GetFieldValue<string[]>(2)), ct, id);
        if (head.Count == 0) return null;

        var rows = await Query("""
            SELECT c.id, b.title, c.heading, s.id, s.parent_id, s.depth, s.heading, s.content
            FROM repertory.mm_chapter c
            JOIN repertory.mm_book b ON b.id=c.mm_book_id
            JOIN repertory.mm_section s ON s.chapter_id=c.id
            WHERE c.remedy_id=$1 ORDER BY c.id, s.sort_order
            """,
            r => (Chapter: r.GetInt32(0), Source: r.GetString(1), Heading: r.GetString(2),
                  Section: new Section(r.GetInt32(3), Int(r, 4), r.GetInt32(5), r.GetString(6), Str(r, 7))), ct, id);
        var mm = rows.GroupBy(x => x.Chapter)
            .Select(g => new MateriaMedica(g.First().Source, g.First().Heading, g.Select(x => x.Section).ToList()))
            .ToList();
        return new(id, head[0].Abbrev, head[0].Name, head[0].Alt, mm);
    }

    public async Task<RepertorizeResult?> Repertorize(RubricWeight[] items, int limit, CancellationToken ct)
    {
        var books = items.Select(i => i.Book).ToArray();
        var ids = items.Select(i => i.RubricId).ToArray();
        var weights = items.Select(i => i.Weight).ToArray();

        var found = await Query("""
            SELECT count(*) FROM unnest($1::text[], $2::int[]) i(book,id)
            JOIN repertory.rubric r ON r.book=i.book AND r.id=i.id
            """, r => r.GetInt64(0), ct, books, ids);
        if (found[0] != items.Length) return null;

        var rows = await Query("""
            WITH hits AS (
                SELECT rr.remedy_id, i.book, i.id AS rubric_id, rr.grade, i.weight
                FROM unnest($1::text[], $2::int[], $3::int[]) i(book,id,weight)
                JOIN repertory.rubric_remedy rr ON rr.book=i.book AND rr.rubric_id=i.id),
            ranked AS (
                SELECT h.remedy_id, m.abbrev, m.name, count(*)::int AS coverage, sum(h.grade*h.weight)::int AS score
                FROM hits h JOIN repertory.remedy m ON m.id=h.remedy_id
                GROUP BY h.remedy_id, m.abbrev, m.name
                ORDER BY coverage DESC, score DESC, m.name LIMIT $4)
            SELECT x.remedy_id,x.abbrev,x.name,x.coverage,x.score,h.book,h.rubric_id,h.grade
            FROM ranked x JOIN hits h USING (remedy_id)
            ORDER BY x.coverage DESC, x.score DESC, x.name, x.remedy_id, h.book, h.rubric_id
            """,
            r => (Id: r.GetInt32(0), Abbrev: r.GetString(1), Name: r.GetString(2), Coverage: r.GetInt32(3),
                  Score: r.GetInt32(4), Match: new Match(r.GetString(5), r.GetInt32(6), r.GetInt16(7))),
            ct, books, ids, weights, limit);

        // GroupBy keeps the order in which keys first appear, so the SQL ranking is preserved.
        var remedies = rows.GroupBy(x => x.Id).Select(g =>
        {
            var x = g.First();
            return new RankedRemedy(x.Id, x.Abbrev, x.Name, x.Coverage, x.Score, g.Select(y => y.Match).ToList());
        }).ToList();
        return new(items.Length, remedies);
    }

    public async Task<Attribution> Attribution(CancellationToken ct)
    {
        var sources = await Query("""
            SELECT title,author,year,publisher,license FROM repertory.book
            UNION ALL SELECT title,author,year,publisher,license FROM repertory.mm_book
            """, r => new Source(r.GetString(0), Str(r, 1), Int(r, 2), Str(r, 3), Str(r, 4)), ct);
        return new("Repertory data from the OOREP project. Duplicate entries merged and reformatted.",
            "https://github.com/nondeterministic/oorep", sources);
    }

    private async Task<List<T>> Query<T>(string sql, Func<NpgsqlDataReader, T> map, CancellationToken ct, params object?[] args)
    {
        await using var cmd = db.CreateCommand(sql);
        foreach (var a in args) cmd.Parameters.Add(new NpgsqlParameter { Value = a ?? DBNull.Value });
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        var list = new List<T>();
        while (await reader.ReadAsync(ct)) list.Add(map(reader));
        return list;
    }

    private static string? Str(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    private static int? Int(NpgsqlDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt32(i);
}
