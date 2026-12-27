using Database.Enums;
using Database.Interfaces;
using Database.Models;
using Database.Services;
using LiveView.Core.Services;
using LiveView.Dto;
using LiveView.Extensions;
using LiveView.Interfaces;
using LiveView.Models.Dependencies;
using Microsoft.Extensions.Logging;
using Mtf.Extensions;
using Mtf.LanguageService;
using Mtf.MessageBoxes.Enums;
using Mtf.Permissions.Enums;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace LiveView.Presenters
{
    public class BasePresenter
    {
        private IView view;
        private readonly FormFactory formFactory;
        private static IEnumerable<GeneralOptionDto> generalOptions;

        protected readonly IGeneralOptionsRepository generalOptionsRepository;

        public BasePresenter(BasePresenterDependencies basePresenterDependencies) :
            this (basePresenterDependencies.GeneralOptionsRepository, basePresenterDependencies.FormFactory)
        { }

        public BasePresenter(IGeneralOptionsRepository generalOptionsRepository, FormFactory formFactory = null)
        {
            this.formFactory = formFactory;
            this.generalOptionsRepository = generalOptionsRepository;
            LoadOptions();
        }

        public void SetView(IView view)
        {
            this.view = view;
        }

        public TFormType CreateForm<TFormType>(params object[] parameters)
            where TFormType : Form
        {
            var form = formFactory.CreateForm<TFormType>(parameters);
            form.FormClosed += (s, e) => form.Dispose();
            return form;
        }

        public TFormType ShowForm<TFormType>(params object[] parameters)
            where TFormType : Form
        {
            var form = CreateForm<TFormType>(parameters);
            view.Show(form);
            return form;
        }

        public TFormType ShowFormWithCloseAction<TFormType>(Action action, params object[] parameters)
            where TFormType : Form
        {
            var form = formFactory.CreateForm<TFormType>(parameters);
            form.FormClosed += (s, e) =>
            {
                form.Dispose();
                action();
            };
            view.Show(form);
            return form;
        }

        public TFormType ShowFormAsDialog<TFormType>(params object[] parameters)
            where TFormType : Form
        {
            var form = formFactory.CreateForm<TFormType>(parameters);
            form.FormClosed += (s, e) => form.Dispose();
            view.ShowDialog(form);
            return form;
        }

        /// <summary>
        /// Displays a form of the specified type as a modal dialog and returns a value 
        /// indicating whether the dialog result was successful (OK or Yes).
        /// </summary>
        /// <typeparam name="TFormType">
        /// The type of the form to be displayed. It must inherit from <see cref="Form"/>.
        /// </typeparam>
        /// <param name="parameters">
        /// An array of parameters to pass to the form's constructor. These are used to initialize 
        /// the form when it is created by the <see cref="formFactory"/>.
        /// </param>
        /// <returns>
        /// <c>true</c> if the dialog result is <see cref="DialogResult.OK"/> or <see cref="DialogResult.Yes"/>; 
        /// otherwise, <c>false</c>.
        /// </returns>
        public bool ShowDialog<TFormType>(params object[] parameters)
            where TFormType : Form
        {
            var form = formFactory.CreateForm<TFormType>(parameters);
            form.FormClosed += (s, e) => form.Dispose();
            return view.ShowDialog(form);
        }

        public void ShowDialogWithReload<TFormType>(params object[] parameters)
            where TFormType : Form
        {
            var form = formFactory.CreateForm<TFormType>(parameters);
            form.FormClosed += (s, e) => form.Dispose();
            view.ShowDialog(form);
            Load();
        }

        public void CloseForm()
        {
            view.Close();
        }

        public bool ShowConfirm(string message, Decide decide = Decide.No)
        {
            return view.ShowConfirm(Lng.Elem("Confirmation"), Lng.Elem(message), decide);
        }

        public bool ShowConfirm(string title, string message, Decide decide = Decide.No)
        {
            return view.ShowConfirm(Lng.Elem(title), Lng.Elem(message), decide);
        }

        public void ShowInfo(string message)
        {
            ShowInfo(Lng.Elem("Information"), message);
        }

        public void ShowInfo(string title, string message)
        {
            view.ShowInfo(Lng.Elem(title), Lng.Elem(message));
        }

        public string ShowInput(string title, string message, string defaultAnswer = "")
        {
            return view.ShowInput(Lng.Elem(title), Lng.Elem(message), Lng.Elem(defaultAnswer));
        }

        public string ShowPasswordInput(string title, string message)
        {
            return view.ShowPasswordInput(Lng.Elem(title), Lng.Elem(message));
        }

        public void ShowError(string title, string message)
        {
            view.ShowError(Lng.Elem(title), Lng.Elem(message));
        }

        public void ShowError(string message)
        {
            view.ShowError(Lng.Elem("General error"), Lng.Elem(message));
        }

        public void ShowError(Exception exception)
        {
#if DEBUG
            view.ShowDebugError(exception);
#else
            view.ShowError(exception);
#endif
        }

        /// <summary>Sends the URL of a custom command to the camera (GET) in the background; shows the error when the camera does not accept it.</summary>
        protected async Task SendCameraFunctionAsync<TLoggerType>(CameraFunction cameraFunction, Camera camera, ILogger<TLoggerType> logger)
        {
            var url = CameraUrl.Resolve(cameraFunction.FunctionCallback, camera);
            var error = await Task.Run(() => UriCaller.SendCommand(url)).ConfigureAwait(true);
            var description = Lng.Elem(cameraFunction.FunctionId.GetDescription());
            if (error == null)
            {
                logger.LogInfo(CameraManagementPermissions.PTZ, "Camera '{0}': '{1}' has been sent.", camera.CameraName, description);
            }
            else
            {
                ShowError($"'{description}': {Lng.Elem(error)}");
            }
        }

        protected static string GetMissingCameraFunctionMessage(CameraFunctionType functionType)
        {
            return $"{Lng.Elem("The camera has no custom command")} '{Lng.Elem(functionType.GetDescription())}'. {Lng.Elem("Add it on the Custom commands tab: the URL that moves the camera to the preset.")}";
        }

        public virtual void Load()
        {
        }

        public void OnResizeOrMoveEnd()
        {
            var viewName = view.GetType().Name;
            var x = $"{viewName}_X";
            var y = $"{viewName}_Y";
            var width = $"{viewName}_Width";
            var height = $"{viewName}_Height";

            generalOptionsRepository.Update(new GeneralOption
            {
                Name = x,
                Value = view.Location.X.ToString(),
                TypeId = OptionType.Int32
            });
            generalOptionsRepository.Update(new GeneralOption
            {
                Name = y,
                Value = view.Location.Y.ToString(),
                TypeId = OptionType.Int32
            });
            generalOptionsRepository.Update(new GeneralOption
            {
                Name = width,
                Value = view.Size.Width.ToString(),
                TypeId = OptionType.Int32
            });
            generalOptionsRepository.Update(new GeneralOption
            {
                Name = height,
                Value = view.Size.Height.ToString(),
                TypeId = OptionType.Int32
            });
            LoadOptions();
        }

        public void InsertFormLocationAndSize()
        {
            var viewName = view.GetType().Name;
            InsertIfMissing($"{viewName}_X", view.Location.X);
            InsertIfMissing($"{viewName}_Y", view.Location.Y);
            InsertIfMissing($"{viewName}_Width", view.Size.Width);
            InsertIfMissing($"{viewName}_Height", view.Size.Height);
            LoadOptions();
        }

        private void InsertIfMissing(string name, int value)
        {
            if (!generalOptions.Any(generalOption => generalOption.Name == name))
            {
                generalOptionsRepository.Insert(new GeneralOption
                {
                    Name = name,
                    Value = value.ToString(),
                    TypeId = OptionType.Int32
                });
            }
        }

        public void SetLocationAndSize()
        {
            var viewName = view.GetType().Name;
            var x = $"{viewName}_X";
            var y = $"{viewName}_Y";
            var width = $"{viewName}_Width";
            var height = $"{viewName}_Height";

            var filtered = generalOptions.Where(generalOption => generalOption.Name.StartsWith($"{viewName}_"));
            var xLocation = filtered.FirstOrDefault(generalOption => generalOption.Name == x);
            var yLocation = filtered.FirstOrDefault(generalOption => generalOption.Name == y);
            var viewWidth = filtered.FirstOrDefault(generalOption => generalOption.Name == width);
            var viewHeight = filtered.FirstOrDefault(generalOption => generalOption.Name == height);

            if (xLocation != null && yLocation != null && viewWidth != null && viewHeight != null)
            {
                var size = new Size(viewWidth.GetValue<int>(), viewHeight.GetValue<int>());
                var location = new Point(xLocation.GetValue<int>(), yLocation.GetValue<int>());
                view.Location = GetVisibleLocation(new Rectangle(location, size), Screen.AllScreens.Select(screen => screen.WorkingArea).ToList(), Screen.PrimaryScreen.WorkingArea);
                view.Size = size;
            }
            else
            {
                InsertFormLocationAndSize();
            }
        }

        /// <summary>The saved place of a window, or the corner of the primary screen if the screen the window was on does not exist any more.</summary>
        public static Point GetVisibleLocation(Rectangle window, IReadOnlyCollection<Rectangle> screens, Rectangle primaryScreen)
        {
            return screens.Any(screen => screen.IntersectsWith(window)) ? window.Location : primaryScreen.Location;
        }

        protected void AddSelectedItemsFromListViewToAnother(ListView sourceListView, ListView destinationListView, Func<ListViewItem, bool> isItemInDestinationListView)
        {
            var itemsToView = new List<ListViewItem>();
            var items = view.GetSelectedItems(sourceListView);
            for (int i = 0; i < items.Count; i++)
            {
                if (!isItemInDestinationListView(items[i]))
                {
                    var item = (ListViewItem)items[i].Clone();
                    SetItemGroup(destinationListView, items[i], item);
                    itemsToView.Add(item);
                }
            }
            view.AddToItems(destinationListView, itemsToView.ToArray());
        }

        protected void AddAllItemsFromListViewToAnother(ListView sourceListView, ListView destinationListView, Func<ListViewItem, bool> isItemInDestinationListView)
        {
            var itemsToView = new List<ListViewItem>();
            var items = view.GetItems(sourceListView);
            for (int i = 0; i < items.Count; i++)
            {
                if (!isItemInDestinationListView(items[i]))
                {
                    var item = (ListViewItem)items[i].Clone();
                    SetItemGroup(destinationListView, items[i], item);
                    itemsToView.Add(item);
                }
            }
            view.AddToItems(destinationListView, itemsToView.ToArray());
        }

        private static void SetItemGroup(ListView destinationListView, ListViewItem originalItem, ListViewItem item)
        {
            if (originalItem.Group != null)
            {
                var groupName = originalItem.Group.Name;

                var targetGroup = destinationListView.Groups
                    .Cast<ListViewGroup>()
                    .FirstOrDefault(g => g.Name == groupName);

                if (targetGroup == null)
                {
                    targetGroup = new ListViewGroup(originalItem.Group.Header, HorizontalAlignment.Left)
                    {
                        Name = groupName
                    };
                    destinationListView.Groups.Add(targetGroup);
                }

                item.Group = targetGroup;
            }
        }

        private void LoadOptions()
        {
            generalOptions = generalOptionsRepository.SelectAll().Select(x => GeneralOptionDto.FromGeneralOption(x));
        }
    }
}
