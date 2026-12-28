using LiveView.Services;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Logging.Abstractions;
using Mtf.Police.Database;
using Mtf.Police.Interfaces;
using Mtf.Police.Models;
using NSubstitute;
using NUnit.Framework;
using System;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    /// <summary>With a database of its own on the LocalDB of this computer, which is deleted at the end.</summary>
    [TestFixture]
    public class PoliceListsTests
    {
        private const string Server = @"Data Source=(localdb)\MSSQLLocalDB;Integrated Security=True;Connect Timeout=60";

        private readonly string connectionString = new SqlConnectionStringBuilder(Server) { InitialCatalog = $"LiveViewPoliceTest_{Guid.NewGuid():N}" }.ConnectionString;
        private PoliceDatabase database;

        [OneTimeSetUp]
        public async Task OneTimeSetUp()
        {
            try
            {
                using (var connection = new SqlConnection(Server))
                {
                    connection.Open();
                }
            }
            catch (SqlException ex)
            {
                Assert.Ignore($"There is no LocalDB on this computer: {ex.Message}");
            }

            database = new PoliceDatabase(connectionString);
            await database.EnsureCreatedAsync();
        }

        [OneTimeTearDown]
        public void OneTimeTearDown()
        {
            if (database != null)
            {
                SqlConnection.ClearAllPools();
                Execute(Server, $"ALTER DATABASE [{database.DatabaseName}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{database.DatabaseName}]");
            }
        }

        [SetUp]
        public void SetUp()
        {
            Execute(connectionString, "DELETE FROM WantedVehiclePlates; DELETE FROM WantedListUpdates");
        }

        [Test]
        public async Task AFreshListIsNotDownloadedAgain()
        {
            await database.UpdatePlatesAsync(CreateKoral("AAA-111", "BBB-222"));
            await database.UpdatePlatesAsync(CreateKoral("BBB-222"));
            var koral = CreateKoral("CCC-333");

            var list = GetWantedPlates(koral);

            Assert.That(list.Value.Plates, Is.EqualTo(new[] { "BBB-222" }), "the other one is not on the list any more");
            Assert.That(koral.ReceivedCalls(), Is.Empty);
        }

        [Test]
        public async Task AnOldListIsUpdatedForTheOtherProgramsToo()
        {
            await database.UpdatePlatesAsync(CreateKoral("AAA-111"));
            Execute(connectionString, "UPDATE WantedListUpdates SET UpdatedAt = DATEADD(DAY, -2, UpdatedAt); UPDATE WantedVehiclePlates SET LastSeenAt = DATEADD(DAY, -2, LastSeenAt)");

            var list = GetWantedPlates(CreateKoral("CCC-333"));

            Assert.That(list.Value.Plates, Is.EqualTo(new[] { "CCC-333" }));
            Assert.That((await new PoliceDatabase(connectionString).ReadPlatesAsync()).Items.Select(plate => plate.OriginalPlate), Is.EquivalentTo(new[] { "AAA-111", "CCC-333" }));
        }

        [Test]
        public async Task TheDownloadOfAnotherProgramIsWaitedFor()
        {
            var page = new TaskCompletionSource<KoralListingPageResult>();
            var started = new TaskCompletionSource();
            var slow = Substitute.For<IKoralService>();
            slow.FetchListingPageAsync(0, Arg.Any<CancellationToken>()).Returns(_ =>
            {
                started.SetResult();
                return page.Task;
            });
            var other = new PoliceDatabase(connectionString).UpdatePlatesAsync(slow);
            await started.Task;
            var koral = CreateKoral("CCC-333");

            var waiting = Task.Run(() => GetWantedPlates(koral));
            await Task.Delay(300);
            Assert.That(waiting.IsCompleted, Is.False);
            page.SetResult(CreatePage("DDD-444"));
            await other;

            Assert.That((await waiting).Value.Plates, Is.EqualTo(new[] { "DDD-444" }));
            Assert.That(koral.ReceivedCalls(), Is.Empty);
        }

        [Test]
        public void ADatabaseThatCannotBeUsedIsLeftOut()
        {
            var unreachable = new PoliceDatabase(@"Data Source=(localdb)\NoSuchInstance;Initial Catalog=Police;Integrated Security=True;Connect Timeout=1");

            Assert.That(PoliceLists.GetWantedPlates(unreachable, CreateKoral(), NullLogger.Instance, TimeSpan.Zero), Is.Null);
            Assert.That(PoliceLists.GetWantedPlates(null, CreateKoral(), NullLogger.Instance, TimeSpan.Zero), Is.Null);
        }

        [Test]
        public void AFailedDownloadIsAnError()
        {
            var koral = Substitute.For<IKoralService>();
            koral.FetchListingPageAsync(0, Arg.Any<CancellationToken>()).Returns(Task.FromException<KoralListingPageResult>(new HttpRequestException()));

            Assert.That(() => GetWantedPlates(koral), Throws.InstanceOf<HttpRequestException>());
        }

        private (System.Collections.Generic.IReadOnlyCollection<string> Plates, DateTime UpdatedAtUtc)? GetWantedPlates(IKoralService koral)
        {
            return PoliceLists.GetWantedPlates(database, koral, NullLogger.Instance, TimeSpan.FromMilliseconds(50), TimeSpan.Zero);
        }

        private static IKoralService CreateKoral(params string[] plates)
        {
            var result = Substitute.For<IKoralService>();
            result.FetchListingPageAsync(0, Arg.Any<CancellationToken>()).Returns(Task.FromResult(CreatePage(plates)));
            return result;
        }

        private static KoralListingPageResult CreatePage(params string[] plates)
        {
            return new KoralListingPageResult(0, plates.Length, plates.Select(plate => new KoralListingRow(plate.Replace("-", String.Empty), plate, null, null, null)).ToList());
        }

        private static void Execute(string connectionString, string command)
        {
            using (var connection = new SqlConnection(connectionString))
            using (var sqlCommand = new SqlCommand(command, connection))
            {
                connection.Open();
                sqlCommand.ExecuteNonQuery();
            }
        }
    }
}
