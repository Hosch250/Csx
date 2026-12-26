using System.Collections.Immutable;
using System.Text.Json;
using Fibra.LanguageServer.Features.Usings;
using Fibra.LanguageServer.Protocol;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Completion;
using Microsoft.CodeAnalysis.Tags;
using CompletionItem = Fibra.LanguageServer.Protocol.CompletionItem;
using RoslynItem = Microsoft.CodeAnalysis.Completion.CompletionItem;

namespace Fibra.LanguageServer.Features;

/// <summary>Roslyn's completion, for the C# in a .csxm file.</summary>
internal sealed class CSharpCompletion
{
    /// <summary>The list that was offered last, for the descriptions that the editor asks for one at a time.</summary>
    private sealed record Offer(int Id, Document Document, IReadOnlyList<RoslynItem> Items);
    private sealed record ItemData(int Offer, int Index);

    private Offer? _last;
    private int _lastId;

    public async Task<IReadOnlyList<CompletionItem>> GetAsync(Completion.Request request, char? typed, CancellationToken cancel)
    {
        if (request.File.ToCode(request.Position) is not { } position || CompletionService.GetService(request.Document) is not { } service) return [];
        var trigger = typed is { } character ? CompletionTrigger.CreateInsertionTrigger(character) : CompletionTrigger.Invoke;
        if (typed is not null && !service.ShouldTriggerCompletion(await request.Document.GetTextAsync(cancel), position, trigger)) return [];

        var found = await service.GetCompletionsAsync(request.Document, position, trigger, cancellationToken: cancel);
        var items = found.ItemsList.Where(item => !item.DisplayText.StartsWith("__", StringComparison.Ordinal)).ToList();
        var offer = _last = new(Interlocked.Increment(ref _lastId), request.Document, items);
        CompletionItem[] offered = await Task.WhenAll(items.Select(async (item, index) => new CompletionItem(item.DisplayTextPrefix + item.DisplayText + item.DisplayTextSuffix, KindOf(item.Tags))
        {
            Detail = item.InlineDescription is "" ? null : item.InlineDescription,
            FilterText = item.FilterText,
            SortText = item.SortText,
            Preselect = item.Rules.MatchPriority == MatchPriority.Preselect ? true : null,
            TextEdit = new(request.Name, await InsertionAsync(service, request.Document, item, cancel)),
            Data = JsonSerializer.SerializeToElement(new ItemData(offer.Id, index)),
        }));
        return [.. offered, .. await TypeCompletion.GetAsync(request, offered, cancel)];
    }

    private static async Task<string> InsertionAsync(CompletionService service, Document document, RoslynItem item, CancellationToken cancel) =>
        item.IsComplexTextEdit ? (await service.GetChangeAsync(document, item, cancellationToken: cancel)).TextChange.NewText ?? item.DisplayText
        : item.Properties.TryGetValue("InsertionText", out var text) ? text : item.DisplayText;

    /// <summary>Adds the description, if the list is still the current one.</summary>
    public async Task<CompletionItem> ResolveAsync(CompletionItem item, CancellationToken cancel)
    {
        if (item.Data?.Deserialize<ItemData>() is not { } data || _last is not { } offer || offer.Id != data.Offer) return item;
        if (CompletionService.GetService(offer.Document) is not { } service) return item;
        var description = await service.GetDescriptionAsync(offer.Document, offer.Items[data.Index], cancel);
        return description is null ? item : item with { Documentation = new(Markdown.From(description.TaggedParts)) };
    }

    private static CompletionItemKind KindOf(ImmutableArray<string> tags) => tags.Select(tag => tag switch
    {
        WellKnownTags.Method or WellKnownTags.ExtensionMethod => CompletionItemKind.Method,
        WellKnownTags.Field => CompletionItemKind.Field,
        WellKnownTags.Local or WellKnownTags.Parameter or WellKnownTags.RangeVariable => CompletionItemKind.Variable,
        WellKnownTags.Class or WellKnownTags.Delegate => CompletionItemKind.Class,
        WellKnownTags.Interface => CompletionItemKind.Interface,
        WellKnownTags.Namespace => CompletionItemKind.Module,
        WellKnownTags.Property => CompletionItemKind.Property,
        WellKnownTags.Enum => CompletionItemKind.Enum,
        WellKnownTags.Keyword => CompletionItemKind.Keyword,
        WellKnownTags.Snippet => CompletionItemKind.Snippet,
        WellKnownTags.EnumMember => CompletionItemKind.EnumMember,
        WellKnownTags.Constant => CompletionItemKind.Constant,
        WellKnownTags.Structure => CompletionItemKind.Struct,
        WellKnownTags.Event => CompletionItemKind.Event,
        WellKnownTags.TypeParameter => CompletionItemKind.TypeParameter,
        _ => CompletionItemKind.Text,
    }).FirstOrDefault(kind => kind != CompletionItemKind.Text, CompletionItemKind.Text);
}
