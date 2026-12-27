using Database.Models;
using LiveView.Core.CustomEventArgs;
using LiveView.Dto;
using LiveView.Extensions;
using Mtf.Extensions;
using Mtf.Network.Services;
using Mtf.Windows.Forms.Extensions;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Net.Sockets;
using System.Runtime.CompilerServices;
using System.Windows.Forms;

namespace LiveView.Services
{
    public static class CameraListProvider
    {
        /// <summary>The lists that already follow the changes of the video sources: they are filled again when the cameras or the agents change.</summary>
        private static readonly ConditionalWeakTable<ListView, object> followedLists = new ConditionalWeakTable<ListView, object>();

        public static void AddCameras(ListView listView, ReadOnlyCollection<Camera> cameras, int cameraIconIndex = -1)
        {
            if (!listView.IsHandleCreated)
            {
                RunWhenHandleCreated(listView, () => AddCameras(listView, cameras, cameraIconIndex));
                return;
            }

            listView.InvokeIfRequired(() =>
            {
                listView.AddItems(cameras, camera => new ListViewItem(camera.CameraName, cameraIconIndex) { Tag = camera });
                AddVideoSources(listView);
                FollowVideoSources(listView);
            });
        }

        private static void FollowVideoSources(ListView listView)
        {
            if (followedLists.TryGetValue(listView, out _))
            {
                return;
            }

            void VideoCaptureSources_Changed(object sender, DictionaryChangedEventArgs<Socket, Dictionary<string, string>> e)
            {
                if (listView.IsHandleCreated)
                {
                    AddSources(listView);
                }
                else if (!listView.IsDisposed)
                {
                    RunWhenHandleCreated(listView, () => AddSources(listView));
                }
            }

            followedLists.Add(listView, null);
            Globals.VideoCaptureSources.Changed += VideoCaptureSources_Changed;
            listView.Disposed += (_, __) => Globals.VideoCaptureSources.Changed -= VideoCaptureSources_Changed;
        }

        private static void RunWhenHandleCreated(ListView listView, Action action)
        {
            void ListView_HandleCreated(object sender, EventArgs e)
            {
                listView.HandleCreated -= ListView_HandleCreated;
                action();
            }

            listView.HandleCreated += ListView_HandleCreated;
        }

        private static void AddSources(ListView listView)
        {
            listView.InvokeIfRequired(() =>
            {
                for (int i = listView.Items.Count - 1; i >= 0; i--)
                {
                    if (listView.Items[i].Tag is VideoSourceDto)
                    {
                        listView.Items.RemoveAt(i);
                    }
                }
                AddVideoSources(listView);
            });
        }

        private static void AddVideoSources(ListView listView)
        {
            foreach (var videoSource in GetVideoSources())
            {
                listView.Items.Add(new ListViewItem($"{videoSource.Agent.ServerIp} - {videoSource.Name}") { Tag = videoSource });
            }
        }

        /// <summary>The video sources (webcams) of the connected agents.</summary>
        public static List<VideoSourceDto> GetVideoSources()
        {
            var result = new List<VideoSourceDto>();
            foreach (var videoCaptureSource in Globals.VideoCaptureSources)
            {
                var remoteEndPoint = videoCaptureSource.Key.GetRemoteEndPointOrNull();
                if (remoteEndPoint == null)
                {
                    continue; // The agent has disconnected, it is removed soon.
                }

                var ipAddress = remoteEndPoint.ToString().GetIpAddressFromEndPoint();
                foreach (var camera in videoCaptureSource.Value)
                {
                    result.Add(new VideoSourceDto
                    {
                        Socket = videoCaptureSource.Key,
                        Name = camera.Key,
                        //EndPoint = camera.Value,
                        EndPoint = $"{ipAddress}:{camera.Value.Split()[0].GetPortFromEndPoint()}"
                    });
                }
            }

            return result;
        }

        public static void PopulateMenuItems<TParent, TChild>(
            ToolStripMenuItem rootItem,
            IEnumerable<TParent> parents,
            Func<TParent, string> parentTextSelector,
            Func<TParent, IEnumerable<TChild>> childSelector,
            Func<TChild, string> childTextSelector,
            EventHandler leafItemClickHandler)
        {
            rootItem.DropDownItems.Clear();
            foreach (var parent in parents)
            {
                var parentItem = new ToolStripMenuItem(parentTextSelector(parent))
                {
                    Tag = parent
                };

                var children = childSelector(parent);
                foreach (var child in children)
                {
                    var childItem = new ToolStripMenuItem(childTextSelector(child))
                    {
                        Tag = child
                    };
                    childItem.Click += leafItemClickHandler;
                    parentItem.DropDownItems.Add(childItem);
                }

                rootItem.DropDownItems.Add(parentItem);
            }
            foreach (var videoCaptureSource in Globals.VideoCaptureSources)
            {
                var remoteEndPoint = videoCaptureSource.Key.GetRemoteEndPointOrNull();
                if (remoteEndPoint == null)
                {
                    continue; // The agent has disconnected, it is removed soon.
                }

                var parentItem = new ToolStripMenuItem(remoteEndPoint.GetEndPointInfo(NetUtils.GetLocalIPAddresses).GetIpAddressFromEndPoint())
                {
                    Tag = videoCaptureSource
                };
                foreach (var camera in videoCaptureSource.Value)
                {
                    var videoSource = new VideoSourceDto
                    {
                        Socket = videoCaptureSource.Key,
                        Name = camera.Key,
                        EndPoint = camera.Value
                    };
                    var childItem = new ToolStripMenuItem(videoSource.Name)
                    {
                        Tag = videoSource
                    };

                    childItem.Click += leafItemClickHandler;
                    parentItem.DropDownItems.Add(childItem);
                }
                rootItem.DropDownItems.Add(parentItem);
            }
        }
    }
}
