using System;
using System.Collections.Generic;

namespace LiveView.Core.Services.FaceMatch
{
    /// <summary>What LiveView asks from LiveView.FaceMatch.exe: are the faces of two pictures the same person?</summary>
    public sealed class FaceMatchRequest
    {
        /// <summary>The first picture (JPEG, PNG or WebP).</summary>
        public byte[] PictureA { get; set; }

        public byte[] PictureB { get; set; }

        /// <summary>Only the numbers of picture A's face are asked (<see cref="FaceMatchResult.Feature"/>), to search it among many faces.</summary>
        public bool FeatureOnly { get; set; }

        /// <summary>Which face of the picture is compared, the biggest is 0.</summary>
        public int FaceA { get; set; }

        public int FaceB { get; set; }

        /// <summary>The age of the person on the picture, when it is known.</summary>
        public double? AgeA { get; set; }

        public double? AgeB { get; set; }

        /// <summary>The year the picture was taken, when it is known.</summary>
        public int? YearA { get; set; }

        public int? YearB { get; set; }

        /// <summary>Compare the proportions and tell the head's turn too. It needs MediaPipe, which sends usage metrics (not the pictures) to Google.</summary>
        public bool Shape { get; set; }
    }

    /// <summary>A remark on what the pictures allow. <see cref="Text"/> is English with {0}, {1}... for <see cref="Values"/>.</summary>
    public sealed class FaceMatchNote
    {
        public string Text { get; set; }

        public string[] Values { get; set; } = Array.Empty<string>();
    }

    /// <summary>The answer of LiveView.FaceMatch.exe.</summary>
    public sealed class FaceMatchResult
    {
        /// <summary>Why there is no result (English, a text of the language file), null when there is.</summary>
        public string Error { get; set; }

        /// <summary>0..100: how likely the two faces belong to the same person.</summary>
        public double Percent { get; set; }

        /// <summary>The cosine of the two faces' numbers (-1..1).</summary>
        public double Likeness { get; set; }

        /// <summary>See <see cref="FaceMatchRequest.FeatureOnly"/>.</summary>
        public float[] Feature { get; set; }

        /// <summary>The word of the percentage, a text of the language file.</summary>
        public string Band { get; set; }

        public List<FaceMatchNote> Notes { get; set; } = new List<FaceMatchNote>();

        /// <summary>The compared faces, turned upright (PNG).</summary>
        public byte[] CropA { get; set; }

        public byte[] CropB { get; set; }

        /// <summary>How many faces were found on the pictures.</summary>
        public int CountA { get; set; }

        public int CountB { get; set; }
    }
}
