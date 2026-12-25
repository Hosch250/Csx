using System.Globalization;

namespace Fibra.Tests;

/// <summary>The culture belongs to the whole program, so these tests can't run next to others.</summary>
[CollectionDefinition(nameof(CultureTests), DisableParallelization = true)]
[Collection(nameof(CultureTests))]
public class CultureTests
{
    private readonly FakeHost _host = new();

    [Fact]
    public void Another_culture_renders_everything_again()
    {
        var (before, beforeUI) = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            _host.Render(Html.p(null, 1.5));
            Assert.Equal("<p>1.5</p>", _host.Html);
            Culture.Set("de-DE");
            Assert.Equal("<p>1,5</p>", _host.Settle());
        }
        finally
        {
            Culture.Reset();
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = (before, beforeUI);
        }
    }
}
