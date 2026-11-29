using OJTMISApi.Models;
using OJTMISApi.Services;
using OJTMISApi.Tests.Support;

namespace OJTMISApi.Tests
{
    public class MoaExpirationTests
    {
        private static readonly DateTime Today = new(2026, 11, 29);

        [Theory]
        [InlineData(-1, MoaExpiration.Expired)]
        [InlineData(0, MoaExpiration.ExpiringSoon)]
        [InlineData(MoaExpiration.ExpiringSoonDays, MoaExpiration.ExpiringSoon)]
        [InlineData(MoaExpiration.ExpiringSoonDays + 1, MoaExpiration.Active)]
        public void Classify_uses_the_expiring_soon_window(int daysFromToday, string expected)
        {
            Assert.Equal(expected, MoaExpiration.Classify(Today.AddDays(daysFromToday), Today));
        }

        [Fact]
        public void Classify_ignores_the_time_of_day()
        {
            Assert.Equal(MoaExpiration.ExpiringSoon, MoaExpiration.Classify(Today.AddHours(1), Today.AddHours(23)));
            Assert.Equal(0, MoaExpiration.DaysRemaining(Today.AddHours(1), Today.AddHours(23)));
        }

        [Fact]
        public void No_expiry_date_has_no_state_and_is_not_expired()
        {
            Assert.Null(MoaExpiration.Classify(null, Today));
            Assert.False(MoaExpiration.IsExpired(new School { Name = "X", MoaExpiry = null }));
            Assert.False(MoaExpiration.IsExpired(null));
        }

        [Fact]
        public void School_reports_state_from_the_office_clock()
        {
            using var clock = new FrozenClock(Today.AddHours(9));
            var school = new School { Name = "PUP", MoaExpiry = Today.AddDays(-3) };

            Assert.Equal(MoaExpiration.Expired, school.MoaState);
            Assert.Equal(-3, school.MoaDaysRemaining);
            Assert.True(MoaExpiration.IsExpired(school));
            Assert.Contains("PUP", MoaExpiration.BlockedMessage(school));
        }
    }
}
