using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DiscordPhoenixInstaller;

public sealed record ProgressInfo(int Percent, string Step);

public sealed class PhoenixInstaller
{
    public const string AppName = "Discord Phoenix";
    public const string ExeName = "DiscordDevelopment.exe";

    public static string InstallDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", AppName);

    public static string InstalledExe => Path.Combine(InstallDir, ExeName);

    private static string StartMenuShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName + ".lnk");

    private static string DesktopShortcut => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

    private readonly InstallerConfig _cfg;

    public PhoenixInstaller(InstallerConfig cfg) => _cfg = cfg;

    public async Task RunAsync(bool desktopShortcut, string? localZip, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        progress.Report(new(0, "Préparation de l'installation..."));
        string? error = localZip == null ? _cfg.Validate() : null;
        if (error != null) throw new InvalidOperationException(error);

        string work = Path.Combine(Path.GetTempPath(), "DiscordPhoenixInstaller", Guid.NewGuid().ToString("N"));
        string zipPath = localZip ?? Path.Combine(work, "package.zip");
        string staging = Path.Combine(work, "extracted");

        try
        {
            Directory.CreateDirectory(work);
            Directory.CreateDirectory(staging);

            if (localZip == null)
            {
                // 1. Téléchargement (2 → 60 %)
                await DownloadAsync(_cfg.DownloadUrl, zipPath, progress, ct);

                // 2. Vérification d'intégrité (60 → 62 %)
                if (!string.IsNullOrWhiteSpace(_cfg.Sha256))
                {
                    progress.Report(new(60, "Vérification de l'intégrité de l'archive..."));
                    string actual = await ComputeSha256Async(zipPath, ct);
                    if (!actual.Equals(_cfg.Sha256.Trim(), StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("La vérification SHA-256 a échoué : l'archive téléchargée ne correspond pas à l'empreinte attendue. Installation interrompue.");
                }
            }
            else
            {
                if (!File.Exists(localZip))
                    throw new FileNotFoundException("Le ZIP sélectionné est introuvable : " + localZip);
                progress.Report(new(60, "Utilisation du ZIP local..."));
            }

            // 3. Extraction (62 → 80 %)
            ExtractSafely(zipPath, staging, progress, ct);
            string sourceRoot = LocateSourceRoot(staging);

            // 4. Installation (80 → 92 %)
            progress.Report(new(80, "Installation dans AppData..."));
            CloseRunningInstance();
            CopyTree(sourceRoot, InstallDir, progress, ct);

            if (!File.Exists(InstalledExe))
                throw new FileNotFoundException($"Vérification échouée : {ExeName} est introuvable dans le dossier d'installation.");

            // 5. Raccourcis (92 → 99 %)
            ct.ThrowIfCancellationRequested();
            progress.Report(new(94, "Création du raccourci..."));
            string? ico = Path.Combine(InstallDir, "app.ico");
            if (!File.Exists(ico)) ico = null;

            Directory.CreateDirectory(Path.GetDirectoryName(StartMenuShortcut)!);
            CreateShortcut(StartMenuShortcut, InstalledExe, InstallDir, ico);
            if (desktopShortcut)
                CreateShortcut(DesktopShortcut, InstalledExe, InstallDir, ico);

            progress.Report(new(100, "Installation terminée !"));
        }
        finally
        {
            try { if (Directory.Exists(work)) Directory.Delete(work, true); } catch { /* nettoyage best effort */ }
        }
    }

    /// <summary>Lance Discord Phoenix depuis son dossier d'installation.</summary>
    public static void Launch()
    {
        if (!File.Exists(InstalledExe))
            throw new FileNotFoundException($"{ExeName} est introuvable : {InstalledExe}");
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = InstalledExe,
                WorkingDirectory = InstallDir,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Impossible de lancer Discord Phoenix : " + ex.Message, ex);
        }
    }

    // ---------- Téléchargement ----------

    private static async Task DownloadAsync(string url, string dest, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        const int maxAttempts = 3;
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                progress.Report(new(2, attempt == 1
                    ? "Téléchargement de Discord Phoenix..."
                    : $"Téléchargement de Discord Phoenix (tentative {attempt}/{maxAttempts})..."));

                using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
                http.DefaultRequestHeaders.UserAgent.ParseAdd("DiscordPhoenixInstaller/1.0");

                using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
                resp.EnsureSuccessStatusCode();

                if (resp.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidOperationException("Redirection vers une source non HTTPS refusée.");

                long? total = resp.Content.Headers.ContentLength;
                long read = 0;
                int lastPct = -1;

                await using (var src = await resp.Content.ReadAsStreamAsync(ct))
                await using (var fs = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true))
                {
                    var buf = new byte[81920];
                    int n;
                    while ((n = await src.ReadAsync(buf, ct)) > 0)
                    {
                        await fs.WriteAsync(buf.AsMemory(0, n), ct);
                        read += n;
                        if (total is > 0)
                        {
                            int dl = (int)(read * 100 / total.Value);
                            if (dl != lastPct)
                            {
                                lastPct = dl;
                                progress.Report(new(2 + dl * 58 / 100, $"Téléchargement de Discord Phoenix... {dl} %"));
                            }
                        }
                        else
                        {
                            progress.Report(new(2, $"Téléchargement de Discord Phoenix... {read / 1024 / 1024} Mo"));
                        }
                    }
                }

                if (read == 0) throw new IOException("Le serveur a renvoyé un fichier vide.");
                if (total.HasValue && read != total.Value)
                    throw new IOException($"Téléchargement incomplet ({read} octets reçus sur {total.Value}).");
                return;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException)
            {
                if (attempt >= maxAttempts)
                    throw new IOException("Échec du téléchargement après plusieurs tentatives. Vérifiez votre connexion Internet. Détail : " + ex.Message, ex);
                await Task.Delay(TimeSpan.FromSeconds(2 * attempt), ct);
            }
        }
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken ct)
    {
        await using var fs = File.OpenRead(path);
        byte[] hash = await SHA256.HashDataAsync(fs, ct);
        return Convert.ToHexString(hash);
    }

    // ---------- Extraction ----------

    private static void ExtractSafely(string zipPath, string destDir, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        string root = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        try
        {
            using var zip = ZipFile.OpenRead(zipPath);
            int total = Math.Max(1, zip.Entries.Count), i = 0;
            foreach (var entry in zip.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string target = Path.GetFullPath(Path.Combine(root, entry.FullName));

                // Protection Zip Slip
                if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Archive refusée : chemin dangereux détecté (" + entry.FullName + ").");

                if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
                {
                    Directory.CreateDirectory(target);
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    entry.ExtractToFile(target, true);
                }

                i++;
                progress.Report(new(62 + i * 18 / total, $"Extraction des fichiers... {i * 100 / total} %"));
            }
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException("Erreur pendant l'extraction : " + ex.Message, ex);
        }
    }

    /// <summary>Trouve le dossier contenant DiscordDevelopment.exe (racine du ZIP ou sous-dossier unique).</summary>
    private static string LocateSourceRoot(string staging)
    {
        if (File.Exists(Path.Combine(staging, ExeName))) return staging;
        var found = Directory.EnumerateFiles(staging, ExeName, SearchOption.AllDirectories).FirstOrDefault();
        if (found == null)
            throw new FileNotFoundException($"L'archive ne contient pas {ExeName}. Elle est peut-être incorrecte ou corrompue.");
        return Path.GetDirectoryName(found)!;
    }

    // ---------- Installation ----------

    private static void CloseRunningInstance()
    {
        if (!Directory.Exists(InstallDir)) return;
        string prefix = InstallDir.TrimEnd('\\') + "\\";

        foreach (var p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(ExeName)))
        {
            try
            {
                string? path = p.MainModule?.FileName;
                if (path == null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;

                if (!p.CloseMainWindow() || !p.WaitForExit(5000))
                {
                    p.Kill(true);
                    p.WaitForExit(5000);
                }
            }
            catch (Win32Exception) { /* accès refusé : processus non lié à l'utilisateur */ }
            catch (InvalidOperationException) { /* déjà terminé */ }
            finally { p.Dispose(); }
        }
    }

    /// <summary>Copie l'arborescence en écrasant les fichiers existants, sans rien supprimer d'autre.</summary>
    private static void CopyTree(string source, string dest, IProgress<ProgressInfo> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(dest);
        foreach (var dir in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(Path.Combine(dest, Path.GetRelativePath(source, dir)));

        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories);
        int total = Math.Max(1, files.Length), i = 0;

        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            string target = Path.Combine(dest, Path.GetRelativePath(source, file));
            CopyWithRetry(file, target, ct);
            i++;
            progress.Report(new(80 + i * 12 / total, $"Installation dans AppData... {i * 100 / total} %"));
        }
    }

    private static void CopyWithRetry(string src, string dst, CancellationToken ct)
    {
        const int attempts = 6;
        for (int a = 1; ; a++)
        {
            try
            {
                File.Copy(src, dst, true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (a >= attempts)
                    throw new IOException($"Impossible de remplacer « {Path.GetFileName(dst)} » (fichier verrouillé ?). Fermez Discord Phoenix puis réessayez. Détail : {ex.Message}", ex);
                ct.ThrowIfCancellationRequested();
                Thread.Sleep(500);
            }
        }
    }

    // ---------- Raccourcis ----------

    private static void CreateShortcut(string lnkPath, string target, string workDir, string? icon)
    {
        Type? t = Type.GetTypeFromProgID("WScript.Shell")
                  ?? throw new InvalidOperationException("Impossible de créer le raccourci (WScript.Shell indisponible).");
        object shellObj = Activator.CreateInstance(t)!;
        try
        {
            dynamic shell = shellObj;
            object scObj = shell.CreateShortcut(lnkPath);
            try
            {
                dynamic sc = scObj;
                sc.TargetPath = target;
                sc.WorkingDirectory = workDir;
                sc.IconLocation = (icon ?? target) + ",0";
                sc.Description = AppName;
                sc.Save();
            }
            finally { Marshal.FinalReleaseComObject(scObj); }
        }
        finally { Marshal.FinalReleaseComObject(shellObj); }
    }
}
