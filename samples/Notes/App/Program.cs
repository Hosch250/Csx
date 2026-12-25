using NotesSample;

var http = new HttpClient { BaseAddress = new(Window.Location.Origin) };
Fibra.Dom.CreateRoot("#app").Render(NotesApp.Create(http));
