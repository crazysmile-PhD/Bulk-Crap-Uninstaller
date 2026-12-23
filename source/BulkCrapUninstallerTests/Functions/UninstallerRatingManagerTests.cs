using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using BulkCrapUninstaller.Functions.Ratings;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace BulkCrapUninstallerTests.Functions
{
    [TestClass]
    public class UninstallerRatingManagerTests
    {
        private static readonly string[] TestEntryNames = ["Test_1", "Test_2", "Test_3", "Test_4"];
        private UninstallerRatingManager _manager = null!;
        private FakeRatingServer _server = null!;

        [TestInitialize]
        public void TestInitialize()
        {
            _server = new FakeRatingServer();
            _manager = new UninstallerRatingManager(1, () => new HttpClient(_server, false)
            {
                BaseAddress = new Uri("https://ratings.example/")
            });
        }

        [TestCleanup]
        public void TestCleanup()
        {
            _manager?.ClearRatings();
            _server?.Dispose();
        }

        [TestMethod]
        public void RefreshStatsTest()
        {
            _manager.FetchRatings();
            Assert.AreEqual(TestEntryNames.Length, _manager.RemoteRatingCount);
        }

        [TestMethod]
        public void GetRatingTest()
        {
            _manager.FetchRatings();
            Assert.IsTrue(_manager.GetRating(TestEntryNames[0]).HasValue);
            Assert.IsFalse(_manager.GetRating("Not in the server data").HasValue);
        }

        [TestMethod]
        public void SetMyRatingTest()
        {
            _manager.FetchRatings();
            Assert.Throws<ArgumentNullException>(() => _manager.SetMyRating(null!, UninstallerRating.Bad));
            Assert.Throws<ArgumentException>(() => _manager.SetMyRating(TestEntryNames[0], UninstallerRating.Unknown));

            _manager.SetMyRating(TestEntryNames[0], UninstallerRating.Good);
            Assert.AreEqual((int)UninstallerRating.Good, _manager.GetRating(TestEntryNames[0]).MyRating);

            _manager.SetMyRating("Test_SetMyRatingTest", UninstallerRating.Bad);
            Assert.AreEqual((int)UninstallerRating.Bad, _manager.GetRating("Test_SetMyRatingTest").MyRating);
        }

        [TestMethod]
        public void UploadRatingsUsesTheSuppliedClientAndClearsThePendingQueue()
        {
            _manager.SetMyRating(TestEntryNames[0], UninstallerRating.Good);
            _manager.UploadRatings();
            _manager.UploadRatings();

            Assert.AreEqual(1, _server.Uploads.Count);
            var query = _server.Uploads[0].Query;
            StringAssert.Contains(query, "userId=1");
            StringAssert.Contains(query, "appId=" + UninstallerRatingManager.Utils.StableHash(TestEntryNames[0]));
            StringAssert.Contains(query, "rating=" + (int)UninstallerRating.Good);
        }

        [TestMethod]
        public void SerializeDeserializeCacheTest()
        {
            _manager.FetchRatings();
            _manager.SetMyRating(TestEntryNames[0], UninstallerRating.Good);
            var count = _manager.RemoteRatingCount + _manager.UserRatingCount;
            var directory = Directory.CreateTempSubdirectory("bcu-rating-tests-");

            try
            {
                _manager.SerializeCache(directory);
                _manager.ClearRatings();
                _manager.DeserializeCache(directory);
                Assert.AreEqual(count, _manager.RemoteRatingCount + _manager.UserRatingCount);
                Assert.AreEqual((int)UninstallerRating.Good, _manager.GetRating(TestEntryNames[0]).MyRating);
            }
            finally
            {
                UninstallerRatingManager.DeleteCache(directory);
                directory.Delete();
            }
        }

        private sealed class FakeRatingServer : HttpMessageHandler
        {
            public List<Uri> Uploads { get; } = new();

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var uri = request.RequestUri ?? throw new InvalidOperationException("A rating request needs an address.");
                var path = uri.AbsolutePath;
                string response;
                if (request.Method == HttpMethod.Get && path.EndsWith("/GetAverageRatingsComp", StringComparison.Ordinal))
                {
                    var ratings = TestEntryNames.Select(name => new UninstallerRatingManager.Utils.AverageRatingEntry
                    {
                        AppId = UninstallerRatingManager.Utils.StableHash(name), AverageRating = 4
                    }).ToArray();
                    response = Convert.ToBase64String(UninstallerRatingManager.Utils.SerializeAndCompress(ratings));
                }
                else if (request.Method == HttpMethod.Get && path.EndsWith("/GetUserRatings", StringComparison.Ordinal))
                    response = "[]";
                else if (request.Method == HttpMethod.Put && path.EndsWith("/SetUserRating", StringComparison.Ordinal))
                {
                    Uploads.Add(uri);
                    response = string.Empty;
                }
                else
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) });
            }
        }
    }
}