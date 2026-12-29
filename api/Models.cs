namespace Repertory.Api;

public record Book(string Abbrev, string Title, string? DisplayTitle, string Language, string? Author,
    int? Year, string? Publisher, string? License);
public record Chapter(int Id, string Name);
public record RubricSummary(string Book, int Id, int ChapterId, string FullPath, int RemedyCount);
public record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, long Total);
public record Crumb(int Id, string Text);
public record RubricChild(int Id, string Text, int RemedyCount);
public record GradedRemedy(int Id, string Abbrev, string Name, int Grade);
public record RubricDetail(string Book, int Id, int ChapterId, string Text, string FullPath, string? Note,
    IReadOnlyList<Crumb> Breadcrumb, IReadOnlyList<RubricChild> Children, IReadOnlyList<GradedRemedy> Remedies);
public record RemedySummary(int Id, string Abbrev, string Name, string[] AltNames);
public record Section(int Id, int? ParentId, int Depth, string Heading, string? Content);
public record MateriaMedica(string Source, string Heading, IReadOnlyList<Section> Sections);
public record RemedyDetail(int Id, string Abbrev, string Name, string[] AltNames, IReadOnlyList<MateriaMedica> MateriaMedica);
public record RubricWeight(string Book, int RubricId, int Weight = 1);
public record RepertorizeRequest(RubricWeight[]? Rubrics, int? Limit);
public record Match(string Book, int RubricId, int Grade);
public record RankedRemedy(int Id, string Abbrev, string Name, int Coverage, int TotalScore, IReadOnlyList<Match> Matches);
public record RepertorizeResult(int RubricCount, IReadOnlyList<RankedRemedy> Remedies);
public record Source(string Title, string? Author, int? Year, string? Publisher, string? License);
public record Attribution(string Notice, string SourceUrl, IReadOnlyList<Source> Sources);
