using System.IO;
using Cinder.App.Features.Annotations;
using Cinder.App.Features.LogViewer;
using Cinder.App.Features.Search;
using Cinder.App.Resources;

namespace Cinder.App.Tests.Features.LogViewer;

public class AnnotationTests
{
    [Fact]
    public async Task RulesBookmarksAndNotesPersistAndUseOriginalLineNumbers()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var store = new AnnotationStore(directory);
        var path = Path.Combine(directory, "example.log");
        try
        {
            using (var document = new LogViewerViewModel(path, new FakeLogSession("INFO success\nWARN retry\nERROR fatal"), "", annotationStore: store))
            {
                await document.IndexAsync();
                document.Annotations.Pattern = "retry";
                document.Annotations.Colour = HighlightColour.Warning;
                document.Annotations.AddRuleCommand.Execute(null);
                document.Annotations.SelectLine(2);
                document.Annotations.ToggleBookmarkCommand.Execute(null);
                document.Annotations.Note = "Check later";
                document.Annotations.SaveNoteCommand.Execute(null);
                var row = document.DisplayRows[1];
                Assert.Equal(HighlightColour.Warning, row.Rule!.Colour);
                Assert.Equal("Check later", row.Annotation!.Note);
                Assert.True(row.Annotation.Bookmarked);
                Assert.Equal("BNH", row.Marks);
            }
            var session = new FakeLogSession("INFO success\nWARN retry\nERROR fatal")
            {
                OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(new FakeSearchSession([new(0, 3, 0, 0, "")]))
            };
            using var reopened = new LogViewerViewModel(path.ToUpperInvariant(), session, "", annotationStore: store);
            await reopened.IndexAsync();
            Assert.Single(reopened.Annotations.Rules);
            var saved = Assert.Single(reopened.Annotations.Lines);
            Assert.Equal(2UL, saved.LineNumber);
            Assert.Equal("Check later", saved.Note);
            reopened.Filter.Query = "fatal";
            await reopened.Filter.ApplyCommand.ExecuteAsync(null);
            await reopened.Annotations.NavigateCommand.ExecuteAsync(saved);
            Assert.Equal(Strings.Filter_LineUnavailable, reopened.NavigationError);
            await reopened.Filter.ClearCommand.ExecuteAsync(null);
            await reopened.Annotations.NavigateCommand.ExecuteAsync(saved);
            Assert.Null(reopened.NavigationError);
            reopened.Annotations.ClearNoteCommand.Execute(null);
            reopened.Annotations.ToggleBookmarkCommand.Execute(null);
            reopened.Annotations.SelectedRule = Assert.Single(reopened.Annotations.Rules);
            reopened.Annotations.RemoveRuleCommand.Execute(null);
            Assert.Empty(store.Load(path).Lines);
            Assert.Empty(store.Load(path).Rules);
        }
        finally { if (Directory.Exists(directory)) { foreach (var file in Directory.GetFiles(directory)) File.Delete(file); Directory.Delete(directory); } }
    }

    [Fact]
    public async Task RegexRulesValidateAndSearchHighlightsRemainIndependent()
    {
        using var session = new FakeLogSession("error retry42")
        {
            OpenSearch = (_, _, _) => Task.FromResult<ISearchSession>(new FakeSearchSession([new(0, 1, 0, 5, "error")]))
        };
        using var document = new LogViewerViewModel("app.log", session, "");
        await document.IndexAsync();
        document.Annotations.Pattern = "[";
        document.Annotations.UseRegex = true;
        document.Annotations.AddRuleCommand.Execute(null);
        Assert.NotNull(document.Annotations.Error);
        Assert.Empty(document.Annotations.Rules);
        document.Annotations.Pattern = @"retry\d+";
        document.Annotations.Colour = HighlightColour.Success;
        document.Annotations.AddRuleCommand.Execute(null);
        document.Search.Query = "error";
        await document.Search.FindCommand.ExecuteAsync(null);
        var row = Assert.Single(document.DisplayRows);
        Assert.Equal(HighlightColour.Success, row.Rule!.Colour);
        Assert.Single(row.Highlights);
    }
}
