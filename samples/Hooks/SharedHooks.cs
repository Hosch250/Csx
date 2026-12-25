namespace HooksSample;

/// <summary>Hooks made of other hooks.</summary>
public static class SharedHooks
{
    public static (bool isOn, Action toggle) UseToggle()
    {
        var (isOn, setIsOn) = UseState(false);
        // In a .cs file, an updater needs ".Update". In .csxm, "setIsOn(on => !on)" means the same.
        return (isOn, UseCallback(() => setIsOn.Update(on => !on), Deps.Once));
    }

    /// <summary>State that is kept in the browser's local storage.</summary>
    public static (string value, Setter<string> set) UseStored(string key, string initial)
    {
        var (value, setValue) = UseState(() => Window.LocalStorage.GetItem(key) ?? initial);
        UseEffect(() => Window.LocalStorage.SetItem(key, value), [key, value]);
        return (value, setValue);
    }
}
