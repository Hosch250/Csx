using NotesSample;

var http = new HttpClient { BaseAddress = new(Window.Location.Origin) };
Csx.Dom.CreateRoot("#app").Render(NotesApp.Create(http));
