using Microsoft.Extensions.Logging.Abstractions;
using OJTMISApi.Models;
using OJTMISApi.Services;
using OJTMISApi.Tests.Support;

namespace OJTMISApi.Tests
{
    public sealed class AvatarStoreTests : IDisposable
    {
        // Smallest valid JPEG and PNG headers are enough: the store checks the data URL, not the pixels.
        private static readonly byte[] Jpeg = { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46 };
        private static readonly byte[] Png = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00 };

        private readonly string _root = Path.Combine(Path.GetTempPath(), "ojt-avatars-" + Guid.NewGuid().ToString("N"));
        private readonly AvatarStore _store;

        public AvatarStoreTests() => _store = new AvatarStore(_root);

        public void Dispose()
        {
            if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
        }

        private static string DataUrl(string type, byte[] bytes) => $"data:{type};base64,{Convert.ToBase64String(bytes)}";

        [Fact]
        public async Task Saves_the_image_as_a_file_and_returns_a_short_url()
        {
            var url = await _store.SaveDataUrlAsync(DataUrl("image/jpeg", Jpeg));

            Assert.StartsWith(AvatarStore.UrlPrefix, url);
            Assert.EndsWith(".jpg", url);
            Assert.True(AvatarStore.IsStoredUrl(url));

            var name = url[AvatarStore.UrlPrefix.Length..];
            Assert.True(_store.TryResolve(name, out var path, out var type));
            Assert.Equal("image/jpeg", type);
            Assert.Equal(Jpeg, await File.ReadAllBytesAsync(path));
        }

        [Fact]
        public async Task Each_upload_gets_a_new_name()
        {
            var first = await _store.SaveDataUrlAsync(DataUrl("image/png", Png));
            var second = await _store.SaveDataUrlAsync(DataUrl("image/png", Png));

            Assert.NotEqual(first, second);
            Assert.EndsWith(".png", first);
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("../appsettings.json")]
        [InlineData("..%2Fsecret.jpg")]
        [InlineData("0123456789abcdef0123456789abcdef.exe")]
        [InlineData("0123456789ABCDEF0123456789ABCDEF.jpg")]
        [InlineData("0123456789abcdef0123456789abcdef.jpg")] // right shape, but no such file
        public void Refuses_names_that_are_not_stored_files(string? name)
        {
            Assert.False(_store.TryResolve(name, out _, out _));
        }

        [Fact]
        public async Task Delete_removes_only_stored_files()
        {
            var url = await _store.SaveDataUrlAsync(DataUrl("image/jpeg", Jpeg));
            var name = url[AvatarStore.UrlPrefix.Length..];

            _store.Delete("data:image/jpeg;base64,AAAA");
            _store.Delete(null);
            _store.Delete("/api/avatars/../../appsettings.json");
            Assert.True(_store.TryResolve(name, out _, out _));

            _store.Delete(url);
            Assert.False(_store.TryResolve(name, out _, out _));
        }

        [Fact]
        public async Task Rejects_a_value_that_is_not_an_image_data_url()
        {
            await Assert.ThrowsAsync<ArgumentException>(() => _store.SaveDataUrlAsync("https://example.com/me.jpg"));
            await Assert.ThrowsAsync<ArgumentException>(() => _store.SaveDataUrlAsync(DataUrl("image/gif", Jpeg)));
        }

        [Fact]
        public async Task Moves_old_data_url_pictures_out_of_the_database_once()
        {
            using var db = TestDb.Create();
            db.Users.AddRange(
                new ApplicationUser { Id = "old", AvatarUrl = DataUrl("image/jpeg", Jpeg) },
                new ApplicationUser { Id = "broken", AvatarUrl = "data:image/jpeg;base64,***" },
                new ApplicationUser { Id = "none", AvatarUrl = null },
                new ApplicationUser { Id = "done", AvatarUrl = "/api/avatars/0123456789abcdef0123456789abcdef.jpg" });
            await db.SaveChangesAsync();

            var moved = await _store.MoveLegacyAvatarsAsync(db, NullLogger.Instance);
            var again = await _store.MoveLegacyAvatarsAsync(db, NullLogger.Instance);

            Assert.Equal(1, moved);
            Assert.Equal(0, again);

            var users = db.Users.ToDictionary(u => u.Id, u => u.AvatarUrl);
            Assert.True(AvatarStore.IsStoredUrl(users["old"]));
            Assert.True(_store.TryResolve(users["old"]![AvatarStore.UrlPrefix.Length..], out var path, out _));
            Assert.Equal(Jpeg, await File.ReadAllBytesAsync(path));
            Assert.Null(users["broken"]);
            Assert.Null(users["none"]);
            Assert.Equal("/api/avatars/0123456789abcdef0123456789abcdef.jpg", users["done"]);
        }
    }
}
