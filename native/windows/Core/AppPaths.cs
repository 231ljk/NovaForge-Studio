namespace NovaForge.Windows.Core;

/// <summary>
/// 应用数据目录。与 Electron 版 userData 语义一致（%APPDATA%\NovaForge Studio\），
/// 但两端各自独立读写，互不覆盖对方文件。
/// </summary>
public sealed class AppPaths
{
    public AppPaths()
    {
        UserData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "NovaForge Studio");
        Directory.CreateDirectory(UserData);

        Toolchain = Path.Combine(UserData, "toolchain");
        Builds = Path.Combine(UserData, "builds");
        Logs = Path.Combine(UserData, "logs");
        Projects = Path.Combine(UserData, "projects");
        Directory.CreateDirectory(Logs);
        Directory.CreateDirectory(Projects);
    }

    public string UserData { get; }
    public string Toolchain { get; }
    public string Builds { get; }
    public string Logs { get; }

    /// <summary>工程源码目录：projects\&lt;projectId&gt;\main.ino。</summary>
    public string Projects { get; }

    /// <summary>Projects 的别名，便于按“目录型”属性访问。</summary>
    public string ProjectsDir => Projects;

    /// <summary>取某个工程的源码目录（不存在时创建）。</summary>
    public string ProjectDir(string projectId)
    {
        var safe = string.IsNullOrWhiteSpace(projectId) ? "draft" : projectId;
        foreach (var ch in Path.GetInvalidFileNameChars()) safe = safe.Replace(ch, '_');
        var dir = Path.Combine(Projects, safe);
        Directory.CreateDirectory(dir);
        return dir;
    }

    public string SettingsFile => Path.Combine(UserData, "settings.json");
    public string DevicesFile => Path.Combine(UserData, "devices.json");
    public string ProjectsFile => Path.Combine(UserData, "projects.json");
    public string ScenesFile => Path.Combine(UserData, "scenes.json");
    public string AccountsFile => Path.Combine(UserData, "accounts.json");
    public string SessionFile => Path.Combine(UserData, "session.json");
    public string LogFile => Path.Combine(Logs, "novaforge.log");
}