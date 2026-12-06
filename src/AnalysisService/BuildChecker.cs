using System.IO.Compression;

/// Проверка на собираемость - код не компилируется, смотрим только на файлы
/// правила:
///   1 файл не пустой
///   2 если zip — архив читается
///   3 есть хотя бы один файл с исходным кодом
///   4 если zip — есть файл проекта
public static class BuildChecker
{
    private static readonly string[] SourceExtensions = [".cs", ".java", ".py", ".cpp", ".c", ".js"];
    private static readonly string[] ProjectFiles = [".csproj", ".sln", "pom.xml", "makefile", "package.json"];

    public static List<string> Check(string fileName, byte[] content)
    {
        var log = new List<string>();

        // 1 пустой файл
        if (content.Length == 0)
        {
            log.Add("FAIL: файл пустой");
            return log;
        }
        log.Add($"OK: размер файла {content.Length} байт");

        // 2 список файлов (содержимое архива или сам файл)
        var isZip = fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase);
        List<string> files;

        if (isZip)
        {
            try
            {
                using var archive = new ZipArchive(new MemoryStream(content));
                files = archive.Entries.Select(e => e.Name.ToLowerInvariant()).ToList();
            }
            catch (InvalidDataException)
            {
                log.Add("FAIL: архив повреждён");
                return log;
            }
            log.Add($"OK: архив читается, файлов внутри: {files.Count}");
        }
        else
        {
            files = [fileName.ToLowerInvariant()];
        }

        // 3 исходный код
        log.Add(files.Any(f => SourceExtensions.Contains(Path.GetExtension(f)))
            ? "OK: есть исходный код"
            : "FAIL: нет файлов с исходным кодом");

        // 4 файл проекта (только для архива)
        if (isZip)
            log.Add(files.Any(f => ProjectFiles.Any(p => f.EndsWith(p)))
                ? "OK: есть файл проекта"
                : "FAIL: нет файла проекта (.csproj, .sln, pom.xml, Makefile, package.json)");

        return log;
    }
}
