using System.Collections.Concurrent;
using GuestbookServer;
using GuestbookShared;
using Microsoft.AspNetCore.Mvc;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseStaticWebAssets();
builder.Services.ConfigureHttpJsonOptions(options => options.SerializerOptions.TypeInfoResolverChain.Insert(0, GuestbookJson.Default));
var app = builder.Build();

// In memory, so a restart empties the guestbook.
var messages = new ConcurrentQueue<Message>();
var photos = new Photos();

app.MapGet("/api/messages", () => messages.ToArray());

app.MapPost("/api/messages", async ([FromForm] string? name, [FromForm] string? text, IFormFile? photo, CancellationToken cancel) =>
{
    await Task.Delay(500, cancel); // so that you can see the app wait

    // The browser checks the fields too, but a request can come from anywhere.
    if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(text)) return Reject("Fill in the name and the message.");
    if (name.Length > 40 || text.Length > 500) return Reject("That's too long.");
    if (text.Contains("://", StringComparison.Ordinal)) return Reject("Links aren't allowed.");
    if (photo?.Length > Message.MaxPhotoSize) return Reject("The photo is larger than 2 MB.");
    var stored = photo is null ? null : await Photos.ReadAsync(photo, cancel);
    if (photo is not null && stored is null) return Reject("The photo has to be a PNG, JPEG, GIF or WebP image.");

    var id = Guid.NewGuid();
    if (stored is not null) photos.Add(id, stored);
    var added = new Message(id, name.Trim(), text.Trim(), DateTimeOffset.UtcNow, stored is null ? null : $"/api/messages/{id}/photo");
    messages.Enqueue(added);
    return Results.Ok(added);
})
    // Room for the largest photo and the other fields.
    .WithMetadata(new RequestSizeLimitAttribute(Message.MaxPhotoSize + 64 * 1024))
    // Nobody signs in, so another site can't misuse a visitor's session. An app with accounts needs the antiforgery check.
    .DisableAntiforgery();

app.MapGet("/api/messages/{id:guid}/photo", (Guid id, HttpResponse response) =>
{
    if (photos.Find(id) is not { } photo) return Results.NotFound();
    response.Headers.XContentTypeOptions = "nosniff";
    return Results.Bytes(photo.Content, photo.Type);
});

app.MapStaticAssets();
app.MapFallbackToFile("index.html");
app.Run();

static IResult Reject(string reason) => Results.BadRequest(new Rejection(reason));
