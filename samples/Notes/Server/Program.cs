using System.Collections.Concurrent;
using NotesShared;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, NotesJson.Default));
var app = builder.Build();

// In memory, so a restart forgets the notes.
var notes = new ConcurrentQueue<Note>([new(Guid.NewGuid(), "This one came from the server")]);

app.MapGet("/api/notes", async (CancellationToken cancel) =>
{
    await Task.Delay(500, cancel); // so that you can see the app wait
    return notes.ToArray();
});

app.MapPost("/api/notes", async (Note note, CancellationToken cancel) =>
{
    await Task.Delay(1000, cancel); // so that you can see the note before it's stored
    if (string.IsNullOrWhiteSpace(note.Text) || note.Text.Length > Note.MaxLength) return Results.BadRequest();
    notes.Enqueue(note);
    return Results.NoContent();
});

app.MapStaticAssets();
app.MapFallbackToFile("index.html");
app.Run();
