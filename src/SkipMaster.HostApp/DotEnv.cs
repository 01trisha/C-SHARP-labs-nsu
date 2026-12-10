namespace SkipMaster.HostApp;

internal static class DotEnv
{
    public static string? Read(string key, string? startDirectory = null)
    {
        //ищем .env от папки сборки, чтобы запуск из ide и терминала работал одинаково
        for (var directory = new DirectoryInfo(startDirectory ?? AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, ".env");
            if (!File.Exists(path))
                continue;

            foreach (string line in File.ReadLines(path))
            {
                string entry = line.Trim();
                if (entry.StartsWith('#'))
                    continue;

                int separator = entry.IndexOf('=');
                if (separator < 0 || entry[..separator].Trim() != key)
                    continue;

                string value = entry[(separator + 1)..].Trim();
                if (value.Length >= 2 && (value[0] is '\'' or '"') && value[^1] == value[0])
                    value = value[1..^1];

                return value;
            }

            return null;
        }

        return null;
    }
}
