using Mtf.Police.Database.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LiveView.Services
{
    /// <summary>
    /// The numbers of the faces of the wanted persons, stored on this computer, so that one face can be held against all of them. This is biometric data of many
    /// people (see Documentation\Face match privacy.md): only the numbers are stored, not the pictures, and who is not on the list any more is removed.
    /// </summary>
    public sealed class WantedFaceIndex
    {
        private const int SaveEvery = 40;

        private readonly string fileName;
        private readonly Dictionary<string, Entry> entries;

        public WantedFaceIndex(string fileName = null)
        {
            this.fileName = fileName ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sziltech", "LiveView", "WantedFaces.json");
            entries = Load(this.fileName);
        }

        /// <summary>The persons whose picture has not been read yet, or has changed.</summary>
        public IReadOnlyList<WantedPerson> Missing(IEnumerable<WantedPerson> persons)
        {
            return persons.Where(person => !entries.TryGetValue(person.KoralRecordId, out var entry) || entry.ImageUrl != person.ImageUrl).ToList();
        }

        /// <summary>
        /// Downloads and reads the missing pictures one after the other, with a pause between the requests. It can be stopped, and it goes on from there the next time.
        /// A picture that cannot be downloaded is tried again the next time.
        /// </summary>
        /// <param name="read">The numbers of the biggest face of a picture, null when there is no face on it.</param>
        public async Task UpdateAsync(IReadOnlyList<WantedPerson> persons, WantedPersonPictures pictures, Func<byte[], Task<float[]>> read,
            IProgress<int> progress, CancellationToken cancellationToken, TimeSpan? pause = null)
        {
            var listed = persons.Select(person => person.KoralRecordId).ToHashSet();
            foreach (var gone in entries.Keys.Where(id => !listed.Contains(id)).ToList())
            {
                entries.Remove(gone);
            }

            var missing = Missing(persons);
            try
            {
                for (var i = 0; i < missing.Count; i++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var person = missing[i];
                    try
                    {
                        var content = await pictures.DownloadAsync(person, cancellationToken).ConfigureAwait(false);
                        entries[person.KoralRecordId] = new Entry { ImageUrl = person.ImageUrl, Feature = content == null ? null : await read(content).ConfigureAwait(false) };
                        if (content != null)
                        {
                            await Task.Delay(pause ?? TimeSpan.FromMilliseconds(500), cancellationToken).ConfigureAwait(false);
                        }
                    }
                    catch (HttpRequestException)
                    {
                        // Tried again the next time.
                    }

                    progress?.Report(i + 1);
                    if ((i + 1) % SaveEvery == 0)
                    {
                        Save();
                    }
                }
            }
            finally
            {
                Save();
            }
        }

        /// <summary>The persons whose faces are the most like <paramref name="feature"/>, the most alike first.</summary>
        public IReadOnlyList<WantedMatch> Rank(float[] feature, IReadOnlyList<WantedPerson> persons, int count)
        {
            var known = persons.Where(person => entries.TryGetValue(person.KoralRecordId, out var entry) && entry.Feature?.Length == feature.Length).ToList();
            return known.Select(person => (person, likeness: entries[person.KoralRecordId].Feature.Zip(feature, (a, b) => (double)a * b).Sum()))
                .OrderByDescending(found => found.likeness)
                .Take(count)
                .Select(found => new WantedMatch(found.person, found.likeness, WantedMatch.Strength(found.likeness, known.Count)))
                .ToList();
        }

        private static Dictionary<string, Entry> Load(string fileName)
        {
            try
            {
                return File.Exists(fileName) ? JsonSerializer.Deserialize<Dictionary<string, Entry>>(File.ReadAllBytes(fileName)) : new Dictionary<string, Entry>();
            }
            catch (JsonException)
            {
                return new Dictionary<string, Entry>(); // read again
            }
        }

        private void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(fileName)));
            var temporary = fileName + ".tmp";
            File.WriteAllBytes(temporary, JsonSerializer.SerializeToUtf8Bytes(entries));
            File.Move(temporary, fileName, true);
        }

        private sealed class Entry
        {
            public string ImageUrl { get; set; }

            public float[] Feature { get; set; }
        }
    }
}
