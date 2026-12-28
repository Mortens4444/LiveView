using Mtf.Police.Database.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace LiveView.Services
{
    /// <summary>Finds the wanted persons by their names and crimes. Every word must be in one of them; the case and the accents of the letters do not matter.</summary>
    public sealed class WantedPersonFilter
    {
        private readonly IReadOnlyList<(WantedPerson Person, string Text)> persons;

        public WantedPersonFilter(IEnumerable<WantedPerson> persons)
        {
            this.persons = persons.Select(person => (person, Simplify($"{person.Name} {person.CrimeDescription}"))).ToList();
        }

        public IReadOnlyList<WantedPerson> Find(string text)
        {
            var words = Simplify(text ?? String.Empty).Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return persons.Where(item => words.All(word => item.Text.Contains(word, StringComparison.Ordinal))).Select(item => item.Person).ToList();
        }

        private static string Simplify(string text)
        {
            var result = new StringBuilder(text.Length);
            foreach (var character in text.Normalize(NormalizationForm.FormD))
            {
                if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
                {
                    result.Append(Char.ToUpperInvariant(character));
                }
            }

            return result.ToString();
        }
    }
}
