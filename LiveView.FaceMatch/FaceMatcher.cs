using LiveView.Core.Services.FaceMatch;
using OpenCvSharp;
using System;
using System.Linq;

namespace LiveView.FaceMatch
{
    /// <summary>Compares the chosen faces of the two pictures of a request.</summary>
    internal sealed class FaceMatcher : IDisposable
    {
        private readonly FaceReader reader = new FaceReader();

        private FaceLandmarker landmarker;

        public void Dispose()
        {
            landmarker?.Dispose();
            reader.Dispose();
        }

        public FaceMatchResult Match(FaceMatchRequest request)
        {
            try
            {
                return request.FeatureOnly ? Read(request) : Compare(request);
            }
            catch (Exception ex) when (ex is OpenCVException || ex is Microsoft.ML.OnnxRuntime.OnnxRuntimeException || ex is ArgumentException || ex is InvalidOperationException || ex is DllNotFoundException)
            {
                Console.Error.WriteLine(ex);
                return new FaceMatchResult { Error = "The faces could not be read." };
            }
        }

        private FaceMatchResult Read(FaceMatchRequest request)
        {
            using (var picture = Cv2.ImDecode(request.PictureA ?? Array.Empty<byte>(), ImreadModes.Color))
            {
                var faces = picture.Empty() ? null : reader.Find(picture);
                if (faces == null || faces.Count == 0)
                {
                    return new FaceMatchResult { Error = "No face was found on picture A." };
                }

                var face = faces[Math.Clamp(request.FaceA, 0, faces.Count - 1)];
                using (var crop = FaceAlignment.Crop(picture, face.Points))
                {
                    return new FaceMatchResult { Feature = reader.Feature(crop), CropA = FaceReader.View(picture, face), CountA = faces.Count };
                }
            }
        }

        private FaceMatchResult Compare(FaceMatchRequest request)
        {
            var result = new FaceMatchResult();
            var pictures = new[] { request.PictureA, request.PictureB };
            var chosen = new[] { request.FaceA, request.FaceB };
            var (features, measures, crops, counts) = (new float[2][], new FaceMeasures[2], new byte[2][], new int[2]);
            var shapes = new FaceShape[2];
            if (request.Shape)
            {
                landmarker = landmarker ?? new FaceLandmarker();
            }

            for (var i = 0; i < 2; i++)
            {
                // ImDecode turns the picture upright by its EXIF.
                using (var picture = Cv2.ImDecode(pictures[i] ?? Array.Empty<byte>(), ImreadModes.Color))
                {
                    var faces = picture.Empty() ? null : reader.Find(picture);
                    if (faces == null || faces.Count == 0)
                    {
                        result.Error = i == 0 ? "No face was found on picture A." : "No face was found on picture B.";
                        return result;
                    }

                    counts[i] = faces.Count;
                    chosen[i] = Math.Clamp(chosen[i], 0, faces.Count - 1);
                    var face = faces[chosen[i]];
                    using (var crop = FaceAlignment.Crop(picture, face.Points))
                    {
                        features[i] = reader.Feature(crop);
                        measures[i] = FaceReader.Measure(crop, face);
                    }

                    crops[i] = FaceReader.View(picture, face);
                    if (request.Shape)
                    {
                        shapes[i] = landmarker.Read(picture, face);
                    }
                }
            }

            var ages = new[] { request.AgeA, request.AgeB };
            var years = new[] { request.YearA, request.YearB };
            var quality = Score.Quality(measures.Min(m => m.Eyes));
            var likeness = features[0].Zip(features[1], (a, b) => (double)a * b).Sum();
            result.Likeness = likeness;
            result.Percent = Score.Percent(likeness, quality, Notes.YearsApart(ages, years));
            result.Band = Score.Band(result.Percent);
            result.Notes = Notes.Make(quality, measures, counts, chosen, ages, years, features.Select(AgeGuess.Guess).ToArray());
            if (request.Shape)
            {
                result.Notes.AddRange(Notes.OfShapes(shapes));
            }

            (result.CropA, result.CropB) = (crops[0], crops[1]);
            (result.CountA, result.CountB) = (counts[0], counts[1]);
            return result;
        }
    }
}
