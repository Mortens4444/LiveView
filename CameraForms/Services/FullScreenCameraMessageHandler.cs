using CameraForms.Interfaces;
using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Dto;
using LiveView.Core.Enums.Network;
using LiveView.Core.Services;
using LiveView.Core.Services.Pipe;
using Mtf.Extensions;
using Mtf.LanguageService;
using Mtf.MessageBoxes;
using Mtf.Network;
using Mtf.Network.EventArg;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace CameraForms.Services
{
    public class FullScreenCameraMessageHandler : IDisposable
    {
        private const int CameraCommandTimeoutInMs = 2000;

        private readonly Client client;
        private readonly IFullScreenCameraCommandFactory fullScreenCameraCommandFactory;
        private readonly Kbd300APtz kbd300APtz;
        private readonly List<CameraFunction> cameraFunctions = new List<CameraFunction>();
        private readonly BackgroundMessageBox messageBox = new BackgroundMessageBox();
        private volatile int runningPattern;

        /// <summary>The camera got a move and no stop yet.</summary>
        private volatile bool moving;

        /// <summary>The window is being closed: a camera moved now would not get its stop any more.</summary>
        private volatile bool exiting;
        private volatile int disposed;
        private string shownCommandError;

        public CameraFunction PtzStop { get; }

        public CameraFunction PtzUp { get; }

        public CameraFunction PtzDown { get; }

        public CameraFunction PtzLeft { get; }

        public CameraFunction PtzRight { get; }

        public CameraFunction PtzUpLeft { get; }

        public CameraFunction PtzUpRight { get; }

        public CameraFunction PtzDownLeft { get; }

        public CameraFunction PtzDownRight { get; }

        public CameraFunction PtzMoveToPresetZero { get; }

        public CameraFunction PtzZoomIn { get; }

        public CameraFunction PtzZoomOut { get; }

        /// <param name="camera">Its username and password replace the placeholders of the commands (see <see cref="CameraUrl"/>).</param>
        public FullScreenCameraMessageHandler(long userId, long cameraId, Camera camera, Form form, DisplayDto display, CameraMode cameraMode, ICameraFunctionRepository cameraFunctionRepository, ICameraRegister cameraRegister)
        {
            client = cameraRegister.RegisterCamera(userId, cameraId, display, ClientDataArrivedEventHandler, cameraMode);

            cameraFunctions = (cameraFunctionRepository?.SelectWhere(new { CameraId = cameraId }) ?? new ReadOnlyCollection<CameraFunction>(new List<CameraFunction>())).ToList();
            foreach (var cameraFunction in cameraFunctions)
            {
                // These are copies of the stored rows, they are never saved.
                cameraFunction.FunctionCallback = CameraUrl.Resolve(cameraFunction.FunctionCallback, camera);
            }

            PtzStop = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Stop);
            PtzUp = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Up);
            PtzDown = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Down);
            PtzLeft = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Left);
            PtzRight = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Right);
            PtzUpLeft = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Up_And_Left);
            PtzUpRight = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Up_And_Right);
            PtzDownLeft = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Down_And_Left);
            PtzDownRight = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Down_And_Right);
            PtzMoveToPresetZero = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Load_Preset_0);
            PtzZoomIn = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Zoom_In);
            PtzZoomOut = cameraFunctions.FirstOrDefault(cameraFunction => cameraFunction.FunctionId == CameraFunctionType.PTZ_Zoom_Out);

            fullScreenCameraCommandFactory = new FullScreenCameraCommandFactory(form, this);
            kbd300APtz = new Kbd300APtz(ExecuteCommands, GoToPreset, TogglePattern);
            CameraCommandQueue.Default.Failed += ShowCommandError;
        }

        public FullScreenCameraMessageHandler(long userId, string serverIp, string videoCaptureSource, Form form, DisplayDto display, CameraMode cameraMode, ICameraFunctionRepository cameraFunctionRepository, ICameraRegister cameraRegister)
        {
            client = cameraRegister.RegisterVideoSource(userId, serverIp, videoCaptureSource, display, ClientDataArrivedEventHandler);

            fullScreenCameraCommandFactory = new FullScreenCameraCommandFactory(form, this);
            kbd300APtz = new Kbd300APtz(ExecuteCommands, GoToPreset, TogglePattern);
        }

        ~FullScreenCameraMessageHandler()
        {
            Dispose(false);
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        protected virtual void Dispose(bool disposing)
        {
            if (Interlocked.Exchange(ref disposed, 1) != 0)
            {
                return;
            }

            CameraCommandQueue.Default.Failed -= ShowCommandError;
            if (disposing)
            {
                client?.Dispose();
            }
        }

        /// <summary>Executes a message of the KBD300A simulator; returns false when it is not a PTZ command.</summary>
        public bool ExecuteKbd300AMessage(string message)
        {
            try
            {
                return kbd300APtz?.Execute(message) ?? false;
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"Execution of a KBD300A message failed in full screen camera: {ex}.");
                messageBox.Show(() => DebugErrorBox.Show(ex));
                return true;
            }
        }

        /// <summary>In the background: the thread of the keyboard receives the stop of the camera too, it must not wait for the user.</summary>
        private void ShowKeyboardError(string message)
        {
            messageBox.Show(() => ErrorBox.Show(Lng.Elem("General error"), message));
        }

        /// <summary>Every error once: a button or a joystick sends many commands, and all of them fail for the same reason.</summary>
        private void ShowCommandError(string error)
        {
            if (Interlocked.Exchange(ref shownCommandError, error) != error)
            {
                _ = Task.Run(() => ErrorBox.Show(Lng.Elem("General error"), Lng.Elem(error)));
            }
        }

        private void GoToPreset(int presetNumber)
        {
            if (!Enum.TryParse($"PTZ_Load_Preset_{presetNumber}", out CameraFunctionType functionType))
            {
                ShowKeyboardError($"{Lng.Elem("There is no custom command for this preset number")}: {presetNumber}.");
                return;
            }

            runningPattern = 0;
            _ = SendCameraFunction(functionType);
        }

        /// <summary>Pattern 1 is the vertical, pattern 2 is the horizontal patrol; the number of the running one stops it.</summary>
        private void TogglePattern(int patternNumber)
        {
            if (patternNumber != 1 && patternNumber != 2)
            {
                ShowKeyboardError($"{Lng.Elem("There is no pattern with this number")}: {patternNumber}. 1: {Lng.Elem(CameraFunctionType.PTZ_Start_Vertical_Patrol.GetDescription())}, 2: {Lng.Elem(CameraFunctionType.PTZ_Start_Horizontal_Patrol.GetDescription())}.");
                return;
            }

            var stop = runningPattern == patternNumber;
            var functionType = patternNumber == 1
                ? (stop ? CameraFunctionType.PTZ_Stop_Vertical_Patrol : CameraFunctionType.PTZ_Start_Vertical_Patrol)
                : (stop ? CameraFunctionType.PTZ_Stop_Horizontal_Patrol : CameraFunctionType.PTZ_Start_Horizontal_Patrol);
            if (SendCameraFunction(functionType))
            {
                runningPattern = stop ? 0 : patternNumber;
            }
        }

        /// <summary>Returns false (and shows it) when the camera has no such custom command.</summary>
        private bool SendCameraFunction(CameraFunctionType functionType)
        {
            var cameraFunction = cameraFunctions.FirstOrDefault(item => item.FunctionId == functionType);
            if (cameraFunction == null)
            {
                ShowKeyboardError($"{Lng.Elem("The camera has no custom command")} '{Lng.Elem(functionType.GetDescription())}'.");
                return false;
            }

            moving = false; // It goes to a preset or on a patrol: a stop would end that.
            CameraCommandQueue.Default.Send(cameraFunction.FunctionCallback);
            return true;
        }

        private void ExecuteCommands(string messages)
        {
            if (exiting)
            {
                return;
            }

            // Any other move ends the patrol: the next press of the Pattern button starts it again.
            runningPattern = 0;
            foreach (var message in messages.Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries))
            {
                // Before the execution: a message that closes the window comes after the move.
                if (PtzPermission.TryGetFunction(message, out var function))
                {
                    moving = function != CameraFunctionType.PTZ_Stop && function != CameraFunctionType.PTZ_Load_Preset_0;
                }
            }

            foreach (var command in fullScreenCameraCommandFactory.CreateCommands(messages))
            {
                command.Execute();
                Console.WriteLine($"{command.GetType().Name} executed in full screen camera.");
            }
        }

        /// <summary>
        /// Stops a camera that is still moving (the window is closed while the button or the joystick is held), and waits a little for the last PTZ command:
        /// without its stop the camera would go on turning after the window is closed.
        /// </summary>
        public void Exit()
        {
            exiting = true;
            if (moving)
            {
                moving = false;
                CameraCommandQueue.Default.Send(PtzStop?.FunctionCallback);
            }

            _ = CameraCommandQueue.Default.Current.Wait(CameraCommandTimeoutInMs);
            SendOnExit($"{NetworkCommand.UnregisterCamera}");
        }

        public void ExitVideoSource()
        {
            SendOnExit($"{NetworkCommand.UnregisterVideoSource}");
        }

        /// <summary>
        /// The client is null when the LiveView server could not be reached at start (see <see cref="CameraRegister"/>),
        /// then there is nothing to unregister. Closing the window must not fail because LiveView is already gone either.
        /// </summary>
        private void SendOnExit(string message)
        {
            if (client == null)
            {
                return;
            }

            try
            {
                client.Send(message, true);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine($"'{message}' cannot be sent to the LiveView server on exit: {ex}");
            }
        }

        private void ClientDataArrivedEventHandler(object sender, DataArrivedEventArgs e)
        {
            try
            {
                ExecuteCommands($"{client.Encoding.GetString(e.Data)}");
            }
            catch (Exception ex)
            {
                var message = $"Message parse or execution failed in full screen camera: {ex}.";
                Console.Error.WriteLine(message);
                DebugErrorBox.Show(ex);
            }
        }
    }
}
