using LiveView.Core.Services;
using NUnit.Framework;
using System;
using System.Text;

namespace LiveView.Tests.Services
{
    [TestFixture]
    public class MessageLineBufferTests
    {
        [Test]
        public void AMessageCutInTwoIsReturnedWhenItIsComplete()
        {
            var buffer = new MessageLineBuffer();

            var first = Append(buffer, "Ping|1\r\nRegisterDisp");
            var second = Append(buffer, "lay|2\r\n");
            var third = Append(buffer, "Ping|3\r\n");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first, Is.EqualTo("Ping|1\r\n"));
                Assert.That(second, Is.EqualTo("RegisterDisplay|2\r\n"));
                Assert.That(third, Is.EqualTo("Ping|3\r\n"));
            }
        }

        [Test]
        public void ACharacterCutInTwoIsKept()
        {
            var buffer = new MessageLineBuffer();
            var message = Encoding.UTF8.GetBytes("Kij\u00e1rat\n");
            var cut = Array.IndexOf(message, (byte)0xC3) + 1;

            var first = buffer.Append(message[..cut]);
            var second = buffer.Append(message[cut..]);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first, Is.Empty);
                Assert.That(Encoding.UTF8.GetString(second), Is.EqualTo("Kij\u00e1rat\n"));
            }
        }

        [Test]
        public void DataWithoutAnyNewLineDoesNotGrowForever()
        {
            var buffer = new MessageLineBuffer();
            var data = new byte[1024 * 1024];

            var first = buffer.Append(data);
            var second = buffer.Append(new byte[1]);
            var third = Append(buffer, "Ping\n");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(first, Is.Empty);
                Assert.That(second, Has.Length.EqualTo(data.Length + 1));
                Assert.That(third, Is.EqualTo("Ping\n"));
            }
        }

        private static string Append(MessageLineBuffer buffer, string text) => Encoding.UTF8.GetString(buffer.Append(Encoding.UTF8.GetBytes(text)));
    }
}
