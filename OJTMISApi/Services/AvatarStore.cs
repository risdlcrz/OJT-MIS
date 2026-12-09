using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OJTMISApi.Data;

namespace OJTMISApi.Services
{
    /// <summary>
    /// Profile pictures, kept as files on disk instead of in the database.
    /// The user's <c>AvatarUrl</c> column holds only the short URL the file is
    /// served at (<c>/api/avatars/{name}</c>).
    ///
    /// File names are 128 random bits. Browsers load the picture with a plain
    /// &lt;img&gt;, which cannot send the sign-in token, so the URL itself is
    /// what keeps a picture from being found by guessing.
    ///
    /// The folder is set by <c>Uploads:AvatarPath</c> (default
    /// <c>App_Data/avatars</c> under the API's content root). Back it up with
    /// the database.
    /// </summary>
    public sealed partial class AvatarStore
    {
        public const string UrlPrefix = "/api/avatars/";
        public const string DefaultPath = "App_Data/avatars";

        private static readonly IReadOnlyDictionary<string, string> ExtensionByType =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["image/jpeg"] = ".jpg",
                ["image/png"] = ".png",
                ["image/webp"] = ".webp"
            };

        private static readonly IReadOnlyDictionary<string, string> TypeByExtension =
            ExtensionByType.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.OrdinalIgnoreCase);

        [GeneratedRegex("^[0-9a-f]{32}\\.(jpg|png|webp)$")]
        private static partial Regex FileNamePattern();

        private readonly string _root;

        public AvatarStore(string root)
        {
            _root = Path.GetFullPath(root);
        }

        public string Root => _root;

        /// <summary>True when the URL points at a file in this store (not an old data URL or anything else).</summary>
        public static bool IsStoredUrl(string? url) =>
            url is not null &&
            url.StartsWith(UrlPrefix, StringComparison.Ordinal) &&
            FileNamePattern().IsMatch(url[UrlPrefix.Length..]);

        /// <summary>
        /// Saves an image given as a <c>data:image/...;base64,</c> URL and
        /// returns the URL it is served at. Check the data URL with
        /// <see cref="UploadValidator.ValidateDataUrl"/> first.
        /// </summary>
        public async Task<string> SaveDataUrlAsync(string dataUrl, CancellationToken ct = default)
        {
            if (!TryDecodeDataUrl(dataUrl, out var bytes, out var contentType) ||
                !ExtensionByType.TryGetValue(contentType, out var extension))
            {
                throw new ArgumentException("Not a supported image data URL.", nameof(dataUrl));
            }

            Directory.CreateDirectory(_root);

            var name = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant() + extension;
            var path = Path.Combine(_root, name);
            var temp = path + ".tmp";

            // Write to a temporary name first so a half-written file is never served.
            await File.WriteAllBytesAsync(temp, bytes, ct);
            File.Move(temp, path);

            return UrlPrefix + name;
        }

        /// <summary>Finds the file for a name taken from the URL. Refuses anything that is not one of our names.</summary>
        public bool TryResolve(string? fileName, out string fullPath, out string contentType)
        {
            fullPath = string.Empty;
            contentType = string.Empty;

            if (fileName is null || !FileNamePattern().IsMatch(fileName)) return false;

            var path = Path.Combine(_root, fileName);
            if (!File.Exists(path)) return false;

            fullPath = path;
            contentType = TypeByExtension[Path.GetExtension(fileName)];
            return true;
        }

        /// <summary>Deletes the file behind a stored URL. Other values (null, old data URLs) are ignored.</summary>
        public void Delete(string? url)
        {
            if (!IsStoredUrl(url)) return;

            var path = Path.Combine(_root, url![UrlPrefix.Length..]);
            try
            {
                File.Delete(path);
            }
            catch (IOException)
            {
                // A file that cannot be removed now only wastes space; the user's change still stands.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        public static bool TryDecodeDataUrl(string dataUrl, out byte[] bytes, out string contentType)
        {
            bytes = Array.Empty<byte>();
            contentType = string.Empty;

            if (!dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase)) return false;

            var comma = dataUrl.IndexOf(',');
            if (comma < 0) return false;

            const string base64Suffix = ";base64";
            var header = dataUrl[5..comma];
            if (!header.EndsWith(base64Suffix, StringComparison.OrdinalIgnoreCase)) return false;

            contentType = header[..^base64Suffix.Length].Trim().ToLowerInvariant();

            try
            {
                bytes = Convert.FromBase64String(dataUrl[(comma + 1)..]);
            }
            catch (FormatException)
            {
                return false;
            }

            return bytes.Length > 0;
        }

        /// <summary>
        /// One-time move of pictures saved before this store existed: every
        /// <c>AvatarUrl</c> that is still a data URL is written to a file and
        /// replaced by its URL. Safe to run on every start; it does nothing once
        /// all are moved. A picture that cannot be decoded is cleared, since
        /// no page could show it.
        /// </summary>
        public async Task<int> MoveLegacyAvatarsAsync(ApplicationDbContext db, ILogger logger, CancellationToken ct = default)
        {
            var ids = await db.Users
                .Where(u => u.AvatarUrl != null && u.AvatarUrl.StartsWith("data:"))
                .Select(u => u.Id)
                .ToListAsync(ct);

            var moved = 0;
            foreach (var id in ids)
            {
                var user = await db.Users.FirstAsync(u => u.Id == id, ct);
                var dataUrl = user.AvatarUrl!;

                if (TryDecodeDataUrl(dataUrl, out _, out var type) && ExtensionByType.ContainsKey(type))
                {
                    user.AvatarUrl = await SaveDataUrlAsync(dataUrl, ct);
                    moved++;
                }
                else
                {
                    logger.LogWarning("Cleared an unreadable profile picture for user {UserId}.", id);
                    user.AvatarUrl = null;
                }

                await db.SaveChangesAsync(ct);
                db.ChangeTracker.Clear();
            }

            if (moved > 0)
            {
                logger.LogInformation("Moved {Count} profile picture(s) from the database to {Path}.", moved, _root);
            }

            return moved;
        }
    }
}
