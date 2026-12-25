using System.Collections.Immutable;
using NotesShared;

namespace NotesSample;

/// <summary>What components get from the context: the notes, and what they can do with them.</summary>
public sealed record NotesStore(ImmutableList<Note> Notes, bool IsLoading, string? Error, Func<string, Task> Add, Action Reload);

/// <summary>NotesProvider gives it its value.</summary>
public sealed partial class NotesContext : Context<NotesStore>
{
    // Only read when there's no provider, which is a mistake.
    public static NotesStore Default => throw new InvalidOperationException("Use this inside <NotesProvider>.");
}
