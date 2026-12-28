using Database.Enums;
using Database.Interfaces;
using Database.Models;
using LiveView.Dto;
using LiveView.Recording;
using Microsoft.Extensions.Logging;
using Mtf.Network.Services;
using Mtf.Police.Services;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;

namespace LiveView.Services.LicensePlates
{
    /// <summary>
    /// Reads the license plates on the pictures of the cameras whose <see cref="Camera.RecognizePlates"/> is set (Camera properties, Motion recording tab)
    /// or that are at an end of a road section, when the logged in user may view them. The plates are looked for among the wanted ones, and the average speed of the cars
    /// is calculated on the road sections. Only the wanted and the too fast ones are stored with their pictures; the others are kept in the memory,
    /// the last <see cref="MaxSightings"/> of them. All of them are stored without a picture too when <see cref="SeenPlates"/> is turned on. Everything runs on the UI thread, except the recognition, the database and the network.
    /// </summary>
    public sealed class LicensePlateMonitor : IDisposable
    {
        public const int MaxSightings = 100;

        /// <summary>
        /// A plate has to be read twice, and a fast car is in the picture only for a second or two: the next picture is read soon after the previous one,
        /// which takes about 0.3 seconds for each camera with motion.
        /// </summary>
        private const int IntervalInMs = 100;

        private static readonly TimeSpan CameraRefreshInterval = TimeSpan.FromSeconds(10);

        /// <summary>The same error is not logged again before this.</summary>
        private static readonly TimeSpan ErrorLogInterval = TimeSpan.FromHours(1);

        private readonly ICameraRepository cameraRepository;
        private readonly IReadLicensePlateRepository readLicensePlateRepository;
        private readonly IRoadSectionRepository roadSectionRepository;
        private readonly ISpeedViolationRepository speedViolationRepository;
        private readonly Func<Camera, bool> mayView;
        private readonly Func<Camera, CameraPictureSource> openPictures;
        private readonly ILogger logger;
        private readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval = IntervalInMs };
        private readonly Dictionary<int, WatchedCamera> watchedCameras = new Dictionary<int, WatchedCamera>();
        private readonly List<LicensePlateSighting> sightings = new List<LicensePlateSighting>();
        private readonly AverageSpeedMeter speedMeter = new AverageSpeedMeter();
        private IReadOnlyList<RoadSection> roadSections = Array.Empty<RoadSection>();
        private LicensePlateReader reader;
        private DateTime nextCameraRefresh;
        private bool busy;
        private bool disposed;
        private string lastError;
        private DateTime lastErrorTime;

        public LicensePlateMonitor(ICameraRepository cameraRepository, IReadLicensePlateRepository readLicensePlateRepository, IRoadSectionRepository roadSectionRepository,
            ISpeedViolationRepository speedViolationRepository, SeenLicensePlateLog seenPlates, WantedPlateCache wantedPlates, Func<Camera, bool> mayView, Func<Camera, CameraPictureSource> openPictures, ILogger logger)
        {
            this.cameraRepository = cameraRepository;
            this.readLicensePlateRepository = readLicensePlateRepository;
            this.roadSectionRepository = roadSectionRepository;
            this.speedViolationRepository = speedViolationRepository;
            this.mayView = mayView;
            this.openPictures = openPictures;
            this.logger = logger;
            SeenPlates = seenPlates;
            WantedPlates = wantedPlates;
            timer.Tick += Timer_Tick;
        }

        /// <summary>A plate was seen, on the UI thread.</summary>
        public event EventHandler<LicensePlateSighting> Seen;

        /// <summary>A car was too fast on a road section, on the UI thread. It is stored already.</summary>
        public event EventHandler<SpeedViolation> Speeding;

        public WantedPlateCache WantedPlates { get; }

        public SeenLicensePlateLog SeenPlates { get; }

        /// <summary>The number of the cameras whose plates are read now.</summary>
        public int CameraCount => watchedCameras.Count;

        /// <summary>The last plates seen since the start, the newest first, without the wanted ones: those are stored.</summary>
        public IReadOnlyList<LicensePlateSighting> Sightings => sightings;

        /// <summary>Call it on the UI thread.</summary>
        public void Start()
        {
            timer.Start();
        }

        /// <summary>The logged in user or a road section has changed.</summary>
        public void RefreshCameras()
        {
            nextCameraRefresh = DateTime.MinValue;
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            timer.Dispose();
            foreach (var camera in watchedCameras.Values)
            {
                camera.Pictures.Dispose();
            }

            watchedCameras.Clear();
            if (!busy)
            {
                reader?.Dispose();
            }
        }

        private async void Timer_Tick(object sender, EventArgs e)
        {
            if (busy)
            {
                return;
            }

            busy = true;
            try
            {
                await CheckCamerasAsync();
            }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                LogOnce(ex);
            }
            finally
            {
                busy = false;
                if (disposed)
                {
                    reader?.Dispose();
                }
            }
        }

        private void LogOnce(Exception ex)
        {
            if (lastError != ex.Message || DateTime.UtcNow - lastErrorTime > ErrorLogInterval)
            {
                lastError = ex.Message;
                lastErrorTime = DateTime.UtcNow;
                logger.LogError(ex, "The license plates of the cameras cannot be read.");
            }
        }

        private async Task CheckCamerasAsync()
        {
            if (DateTime.UtcNow >= nextCameraRefresh)
            {
                nextCameraRefresh = DateTime.UtcNow + CameraRefreshInterval;
                // Without a camera too: the plates of the previous days have to be deleted in any case.
                await SeenPlates.DeleteOldAsync();
                var sections = await Task.Run(() => roadSectionRepository.SelectAll());
                var cameras = await Task.Run(() => cameraRepository.SelectAll()
                    .Where(camera => camera.RecognizePlates || sections.Any(section => section.FirstCameraId == camera.Id || section.SecondCameraId == camera.Id)).ToList());
                if (disposed)
                {
                    return;
                }

                roadSections = sections;
                SelectCameras(cameras.Where(mayView).ToList());
            }

            if (watchedCameras.Count == 0)
            {
                return;
            }

            WantedPlates.KeepUpToDate();
            foreach (var camera in watchedCameras.Values.ToList())
            {
                var picture = camera.Pictures.LatestWithTime;
                if (picture == null || ReferenceEquals(picture, camera.LastPicture))
                {
                    continue;
                }

                camera.LastPicture = picture;
                try
                {
                    var plates = await Task.Run(() => camera.Read(picture, reader ??= new LicensePlateReader()));
                    foreach (var plate in plates)
                    {
                        plate.CameraId = camera.Id;
                        await ReportAsync(plate);
                    }
                }
                catch (Exception ex) when (!(ex is OutOfMemoryException))
                {
                    // E.g. a damaged picture: the other cameras go on.
                    LogOnce(ex);
                }

                if (disposed)
                {
                    return;
                }
            }
        }

        private void SelectCameras(List<Camera> cameras)
        {
            // A changed address or password needs a new connection.
            foreach (var removed in watchedCameras.Values.Where(watched => !cameras.Any(camera => camera.Id == watched.Id && GetAddress(camera) == watched.Address)).ToList())
            {
                removed.Pictures.Dispose();
                watchedCameras.Remove(removed.Id);
            }

            foreach (var camera in cameras.Where(camera => !watchedCameras.ContainsKey(camera.Id)))
            {
                var pictures = openPictures(camera);
                if (pictures != null)
                {
                    watchedCameras.Add(camera.Id, new WatchedCamera(camera.Id, GetAddress(camera), pictures));
                }
            }
        }

        private static string GetAddress(Camera camera)
        {
            return String.Join("\n", camera.StreamUrl, camera.IpAddress, camera.EncryptedUsername, camera.EncryptedPassword, camera.FullscreenMode, camera.VideoSourceId);
        }

        private async Task ReportAsync(LicensePlateSighting sighting)
        {
            sighting.Status = await Task.Run(() => WantedPlates.IsWantedAsync(sighting.LicensePlate)) switch
            {
                true => LicensePlateStatus.Wanted,
                false => LicensePlateStatus.NotWanted,
                null => LicensePlateStatus.MayBeWanted
            };
            if (sighting.Status == LicensePlateStatus.NotWanted)
            {
                sightings.Insert(0, sighting);
                if (sightings.Count > MaxSightings)
                {
                    sightings.RemoveAt(sightings.Count - 1);
                }
            }
            else
            {
                logger.LogWarning($"License plate {sighting.LicensePlate} was seen by camera {sighting.CameraId}, " +
                    (sighting.Status == LicensePlateStatus.Wanted ? "it is wanted (police.hu)." : "it is on the list of the wanted plates (police.hu could not be asked)."));
                await StoreAsync(sighting);
            }

            sighting.IsLogged = await SeenPlates.AddAsync(sighting);
            if (disposed)
            {
                return;
            }

            Seen?.Invoke(this, sighting);
            foreach (var (section, first) in speedMeter.Add(sighting, roadSections))
            {
                await StoreAsync(first);
                await StoreAsync(sighting);
                var violation = new SpeedViolation
                {
                    FirstReadLicensePlateId = first.Id.Value,
                    SecondReadLicensePlateId = sighting.Id.Value,
                    DistanceInMeters = section.DistanceInMeters,
                    SpeedLimit = section.SpeedLimit,
                    LicensePlate = sighting.LicensePlate,
                    FirstCameraId = first.CameraId,
                    SecondCameraId = sighting.CameraId,
                    FirstReadDate = first.TimeUtc,
                    SecondReadDate = sighting.TimeUtc
                };
                violation.Id = await Task.Run(() => speedViolationRepository.InsertAndReturnId<int>(violation));
                if (disposed)
                {
                    return;
                }

                Speeding?.Invoke(this, violation);
            }
        }

        private async Task StoreAsync(LicensePlateSighting sighting)
        {
            if (sighting.Id == null)
            {
                sighting.Id = await Task.Run(() => readLicensePlateRepository.InsertAndReturnId<int>(new ReadLicensePlate
                {
                    CameraId = sighting.CameraId,
                    LicensePlate = sighting.LicensePlate,
                    ReadDate = sighting.TimeUtc,
                    Confidence = sighting.Confidence,
                    Status = sighting.Status,
                    Image = sighting.Picture
                }));
            }
        }

        private sealed class WatchedCamera
        {
            /// <summary>Percent of the picture. The recognition is slow, it runs only while something moves.</summary>
            private const double MinimumChange = 0.2;

            /// <summary>A car that has stopped is read a few times more. Not a time: the first readings are slow.</summary>
            private const int PicturesAfterChange = 5;

            private readonly MotionDetector motionDetector = new MotionDetector();
            private readonly LicensePlateVotes votes = new LicensePlateVotes();
            private int picturesToRead = PicturesAfterChange;

            public WatchedCamera(int id, string address, CameraPictureSource pictures)
            {
                Id = id;
                Address = address;
                Pictures = pictures;
            }

            public int Id { get; }

            public string Address { get; }

            public CameraPictureSource Pictures { get; }

            public CameraPicture LastPicture { get; set; }

            public IReadOnlyList<LicensePlateSighting> Read(CameraPicture cameraPicture, LicensePlateReader reader)
            {
                // The agents send WebP, which Bitmap cannot read.
                using (var image = FrameDecoder.Decode(cameraPicture.Content))
                using (var picture = image as Bitmap ?? new Bitmap(image))
                {
                    if (motionDetector.Measure(GetLuma(picture)) >= MinimumChange)
                    {
                        picturesToRead = PicturesAfterChange;
                    }

                    if (picturesToRead == 0)
                    {
                        return Array.Empty<LicensePlateSighting>();
                    }

                    picturesToRead--;
                    return votes.Add(reader.Read(picture), cameraPicture);
                }
            }

            private static byte[] GetLuma(Bitmap picture)
            {
                var pixels = LicensePlateReader.GetPixels(picture, new Rectangle(0, 0, picture.Width, picture.Height), MotionDetector.SampleWidth, MotionDetector.SampleHeight,
                    new Rectangle(0, 0, MotionDetector.SampleWidth, MotionDetector.SampleHeight));
                var result = new byte[MotionDetector.SampleLength];
                for (var i = 0; i < result.Length; i++)
                {
                    result[i] = MotionDetector.Luma(pixels[i * 3], pixels[i * 3 + 1], pixels[i * 3 + 2]);
                }

                return result;
            }
        }
    }
}
