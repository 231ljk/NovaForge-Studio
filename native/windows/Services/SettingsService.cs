namespace NovaForge.Windows.Services;

public sealed class SettingsService
{
    private readonly string _path;

    public SettingsService(string settingsFile)
    {
        _path = settingsFile;
        Current = JsonStore.Load(settingsFile, () => new NovaForge.Windows.Models.AppSettings());
    }

    public NovaForge.Windows.Models.AppSettings Current { get; private set; }

    public event EventHandler? Changed;

    public void Save()
    {
        try
        {
            JsonStore.Save(_path, Current);
            Changed?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            Log.Error("保存设置失败", ex);
        }
    }

    public void Reload()
    {
        Current = JsonStore.Load(_path, () => new NovaForge.Windows.Models.AppSettings());
        Changed?.Invoke(this, EventArgs.Empty);
    }
}