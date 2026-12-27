using Database.Interfaces;
using LiveView.Forms;
using Microsoft.Extensions.Logging;

namespace LiveView.Models.Dependencies
{
    public class MotionPopupPresenterDependencies : BasePresenterDependencies
    {
        public MotionPopupPresenterDependencies(
            IGeneralOptionsRepository generalOptionsRepository,
            IVideoServerRepository videoServerRepository,
            ILogger<MotionPopup> logger)
            : base(generalOptionsRepository)
        {
            VideoServerRepository = videoServerRepository;
            Logger = logger;
        }

        public IVideoServerRepository VideoServerRepository { get; private set; }

        public ILogger<MotionPopup> Logger { get; private set; }
    }
}
