namespace Cinder.App.Features.Filters;

internal sealed record SavedFilter(string Query, bool Exclude, bool UseRegex, bool MatchCase)
{
    internal bool IsValid => !string.IsNullOrEmpty(Query);
}
