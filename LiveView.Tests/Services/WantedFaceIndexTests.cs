using LiveView.Services;
using Mtf.Police.Database.Models;
using NSubstitute;
using NUnit.Framework;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class WantedFaceIndexTests
    {
        [Test]
        public async Task TheMostAlikeComesFirstAndTheRemovedPersonIsForgotten()
        {
            var fileName = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid()}.json");
            var persons = new[] { Person("1"), Person("2"), Person("3") };
            var pictures = Substitute.For<WantedPersonPictures>((HttpClient)null);
            pictures.DownloadAsync(default, default).ReturnsForAnyArgs(call => Task.FromResult(new[] { Byte.Parse(call.Arg<WantedPerson>().KoralRecordId) }));
            // Person 3 has no face on the picture.
            Task<float[]> Read(byte[] content) => Task.FromResult(content[0] == 1 ? new[] { 0f, 1f } : content[0] == 2 ? new[] { 1f, 0f } : null);
            try
            {
                await new WantedFaceIndex(fileName).UpdateAsync(persons, pictures, Read, null, CancellationToken.None, TimeSpan.Zero);
                var index = new WantedFaceIndex(fileName);

                Assert.That(index.Missing(persons), Is.Empty);
                var matches = index.Rank(new[] { 1f, 0f }, persons, 5);
                Assert.That(matches.Select(match => match.Person.KoralRecordId), Is.EqualTo(new[] { "2", "1" }));
                Assert.That(matches[0].StrengthName, Is.EqualTo("Strong likeness"));
                Assert.That(matches[1].StrengthName, Is.EqualTo("Weak likeness"));

                await index.UpdateAsync(new[] { persons[0] }, pictures, Read, null, CancellationToken.None, TimeSpan.Zero);
                Assert.That(new WantedFaceIndex(fileName).Missing(persons).Select(person => person.KoralRecordId), Is.EqualTo(new[] { "2", "3" }));
            }
            finally
            {
                File.Delete(fileName);
            }
        }

        private static WantedPerson Person(string id)
        {
            return new WantedPerson(id, $"Teszt {id}", null, $"https://police.hu/{id}.jpg", DateTime.UtcNow);
        }
    }
}
