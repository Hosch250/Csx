using System.Collections.Concurrent;
using GuestbookShared;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, GuestbookJson.Default));
var app = builder.Build();

// In memory, so a restart empties the guestbook.
var messages = new ConcurrentQueue<Message>();
var lastId = 0;

app.MapGet("/api/messages", () => messages.ToArray());

app.MapPost("/api/messages", async (NewMessage message) =>
{
    await Task.Delay(500); // so that you can see the app wait

    // The browser checks the fields too, but a request can come from anywhere.
    if (string.IsNullOrWhiteSpace(message.Name) || string.IsNullOrWhiteSpace(message.Text)) return Reject("Fill in both fields.");
    if (message.Name.Length > 40 || message.Text.Length > 500) return Reject("That's too long.");
    if (message.Text.Contains("://", StringComparison.Ordinal)) return Reject("Links aren't allowed.");

    var added = new Message(Interlocked.Increment(ref lastId), message.Name.Trim(), message.Text.Trim(), DateTimeOffset.UtcNow);
    messages.Enqueue(added);
    return Results.Ok(added);
});

app.MapStaticAssets();
app.MapFallbackToFile("index.html");
app.Run();

static IResult Reject(string reason) => Results.BadRequest(new Rejection(reason));
