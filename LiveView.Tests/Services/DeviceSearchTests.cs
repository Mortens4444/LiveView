using LiveView.Services;
using NUnit.Framework;
using System.Linq;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class DeviceSearchTests
    {
        private string devices;
        private DeviceSearch search;

        [SetUp]
        public void Setup()
        {
            devices = "1 2";
            search = new DeviceSearch(() => devices);
        }

        [Test]
        public void NothingIsSearchedWhileTheDevicesAreTheSame()
        {
            Assert.That(search.IsDue(), Is.False);
        }

        [TestCase("1 2 3", TestName = "ANewDeviceIsSearchedAFewTimes")]
        [TestCase("1", TestName = "ARemovedDeviceIsAChangeToo")]
        [TestCase(null, TestName = "AnUnknownListIsAChangeToo")]
        public void SearchedAFewTimesAfterAChange(string changed)
        {
            devices = changed;

            Assert.That(CountSearches(), Is.EqualTo(DeviceSearch.AttemptsAfterAChange));
        }

        [Test]
        public void ALostDeviceIsSearchedWithoutAChangeToo()
        {
            search.Restart();

            Assert.That(CountSearches(), Is.EqualTo(DeviceSearch.AttemptsAfterAChange));
        }

        private int CountSearches()
        {
            return Enumerable.Range(0, 20).Count(_ => search.IsDue());
        }
    }
}
