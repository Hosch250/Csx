namespace Acme.Ui;

/// <summary>Hooks can be shipped like any other method.</summary>
public static class Hooks
{
    /// <summary>State that is on or off, and a function that switches it.</summary>
    public static (bool isOn, Action toggle) UseToggle(bool initial = false)
    {
        var (isOn, setIsOn) = UseState(initial);
        return (isOn, UseCallback(() => setIsOn.Update(on => !on), Deps.Once));
    }
}
