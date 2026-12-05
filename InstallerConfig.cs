using System.Text.Json;

namespace DiscordPhoenixInstaller;

/// <summary>
/// Configuration de l'installateur.
///
/// >>> CONFIGURER L'URL ICI (ou dans installer.config.json, à côté de l'EXE) <<<
///
/// L'URL doit être HTTPS et pointer vers l'archive ZIP officielle de Discord Phoenix.
/// Aucune URL n'est inventée : tant qu'elle est vide, l'installation est bloquée.
/// </summary>
public sealed class InstallerConfig
{
    // ====== A RENSEIGNER ======
    public const string DefaultDownloadUrl = "";   // ex. "https://.../DiscordPhoenix.zip"
    public const string DefaultSha256 = "";        // 64 caractères hexadécimaux, optionnel mais recommandé
    // ==========================

    public string DownloadUrl { get; set; } = DefaultDownloadUrl;
    public string Sha256 { get; set; } = DefaultSha256;

    /// <summary>Charge installer.config.json s'il existe à côté de l'EXE ; il remplace les valeurs par défaut non vides.</summary>
    public static InstallerConfig Load()
    {
        var cfg = new InstallerConfig();
        try
        {
            string dir = Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;
            string path = Path.Combine(dir, "installer.config.json");
            if (File.Exists(path))
            {
                var fromFile = JsonSerializer.Deserialize<InstallerConfig>(File.ReadAllText(path),
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip });
                if (fromFile != null)
                {
                    if (!string.IsNullOrWhiteSpace(fromFile.DownloadUrl)) cfg.DownloadUrl = fromFile.DownloadUrl.Trim();
                    if (!string.IsNullOrWhiteSpace(fromFile.Sha256)) cfg.Sha256 = fromFile.Sha256.Trim();
                }
            }
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException("Le fichier installer.config.json est invalide : " + ex.Message, ex);
        }
        return cfg;
    }

    /// <summary>Retourne un message d'erreur si la configuration est inutilisable, sinon null.</summary>
    public string? Validate()
    {
        if (string.IsNullOrWhiteSpace(DownloadUrl))
            return "Aucune URL de téléchargement n'est configurée.\n" +
                   "Renseignez « DownloadUrl » dans installer.config.json (à côté de l'EXE) ou dans InstallerConfig.cs.";
        if (!Uri.TryCreate(DownloadUrl, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            return "L'URL de téléchargement doit être une URL HTTPS valide.";
        if (!string.IsNullOrWhiteSpace(Sha256) && !System.Text.RegularExpressions.Regex.IsMatch(Sha256.Trim(), "^[0-9a-fA-F]{64}$"))
            return "La valeur SHA-256 configurée est invalide (64 caractères hexadécimaux attendus).";
        return null;
    }
}
