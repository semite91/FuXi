using DotNetEnv;

namespace FuXi.Api;

/// <summary>Loads the git-ignored env file into the process environment.</summary>
public static class EnvironmentFile
{
    public const string PATH_VARIABLE = "FUXI_ENV_FILE";
    public const string DEFAULT_FILE_NAME = ".env";

    /// <summary>
    /// Loads the file named by FUXI_ENV_FILE, or the nearest .env file above the
    /// current directory. Values from the file win over existing variables.
    /// </summary>
    public static void Load()
    {
        var path = Environment.GetEnvironmentVariable(PATH_VARIABLE);
        if (string.IsNullOrWhiteSpace(path))
        {
            Env.TraversePath().Load(DEFAULT_FILE_NAME);
            return;
        }

        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"{PATH_VARIABLE} points to a missing file.", path);
        }

        Env.Load(path);
    }

    /// <summary>Adds KEY=value to the env file in use, so the value survives a restart. False when there is no env file.</summary>
    public static bool TryAppend(string key, string value)
    {
        var path = Environment.GetEnvironmentVariable(PATH_VARIABLE);
        if (string.IsNullOrWhiteSpace(path))
        {
            path = FindDefaultFile();
        }

        if (path is null || !File.Exists(path))
        {
            return false;
        }

        try
        {
            File.AppendAllText(path, $"{Environment.NewLine}{key}={value}{Environment.NewLine}");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A read-only or locked file: the caller keeps the value in memory.
            return false;
        }

        return true;
    }

    /// <summary>True when FUXI_ENV_FILE is set or a .env file exists in or above the current directory.</summary>
    public static bool IsAvailable() =>
        !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(PATH_VARIABLE)) || HasDefaultFileAbove();

    private static bool HasDefaultFileAbove() => FindDefaultFile() is not null;

    // Same search as Env.TraversePath(): the current directory, then each parent.
    private static string? FindDefaultFile()
    {
        for (var directory = new DirectoryInfo(Directory.GetCurrentDirectory()); directory is not null; directory = directory.Parent)
        {
            var path = Path.Combine(directory.FullName, DEFAULT_FILE_NAME);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }
}
