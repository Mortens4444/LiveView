using System;

namespace LiveView.Recording
{
    /// <summary>
    /// Decodes the sound of the Netwave cameras: IMA ADPCM, 4 bits per sample, the first sample in the upper half of a byte. The state goes on from packet to
    /// packet.
    /// </summary>
    /// <remarks>
    /// The camera encodes one common sound for everybody since it was switched on, and does not tell its state to who connects later (checked with a Maginon IPC).
    /// So the decoder starts with the smallest step: the sound is quieter than the real one until the first silence, where the two steps meet, but it is not distorted.
    /// The decoded sound may be shifted too: a high-pass filter takes the shift out.
    /// </remarks>
    public sealed class ImaAdpcmDecoder
    {
        private const double HighPassFactor = 0.995;

        private static readonly int[] IndexChanges = { -1, -1, -1, -1, 2, 4, 6, 8 };

        private static readonly int[] Steps =
        {
            7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66, 73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209,
            230, 253, 279, 307, 337, 371, 408, 449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066, 2272, 2499, 2749,
            3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630, 9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623,
            27086, 29794, 32767
        };

        private int value;
        private int stepIndex;
        private double previousValue;
        private double filtered;

        /// <returns>16-bit little-endian samples, two for every byte of <paramref name="data"/>.</returns>
        public byte[] Decode(ReadOnlySpan<byte> data)
        {
            var result = new byte[data.Length * 4];
            for (var i = 0; i < data.Length; i++)
            {
                WriteSample(result, i * 4, data[i] >> 4);
                WriteSample(result, (i * 4) + 2, data[i] & 0x0F);
            }
            return result;
        }

        private void WriteSample(byte[] result, int position, int code)
        {
            var step = Steps[stepIndex];
            var difference = step >> 3;
            if ((code & 4) != 0)
            {
                difference += step;
            }
            if ((code & 2) != 0)
            {
                difference += step >> 1;
            }
            if ((code & 1) != 0)
            {
                difference += step >> 2;
            }

            value = Math.Clamp((code & 8) != 0 ? value - difference : value + difference, Int16.MinValue, Int16.MaxValue);
            stepIndex = Math.Clamp(stepIndex + IndexChanges[code & 7], 0, Steps.Length - 1);

            filtered = value - previousValue + (HighPassFactor * filtered);
            previousValue = value;
            var sample = (short)Math.Clamp(Math.Round(filtered), Int16.MinValue, Int16.MaxValue);
            result[position] = (byte)sample;
            result[position + 1] = (byte)(sample >> 8);
        }
    }
}
