using LiveView.Dto;
using System;
using System.Collections.Generic;
using System.Drawing;

namespace LiveView.Interfaces
{
    /// <summary>Shows the 3D model (glb) of a map with the objects of the map: the model can be rotated and zoomed.</summary>
    public interface IMap3DView
    {
        bool Visible { get; set; }

        /// <summary>An object was clicked (not in the editor). The argument is the id of the object.</summary>
        event EventHandler<string> ObjectClicked;

        /// <summary>The menu of an object was asked for in the editor: the id of the object and the point in the view.</summary>
        event EventHandler<(string Id, Point Location)> ObjectMenuRequested;

        /// <summary>An object was moved or resized in the editor.</summary>
        event EventHandler<(string Id, Map3DPoint Position, Size Size)> ObjectChanged;

        /// <summary>The answer to <see cref="PickPoint"/>.</summary>
        event EventHandler<Map3DPoint> PointPicked;

        /// <param name="model">The content of a glb file, null when there is nothing to show.</param>
        /// <param name="editable">The objects can be moved and resized, and they have a menu; otherwise they can be clicked.</param>
        void ShowModel(byte[] model, bool editable);

        void ShowObjects(IReadOnlyCollection<Map3DObject> objects);

        /// <summary>Asks for the place on the model or next to it that is seen at the given point of the view, or in its middle; <see cref="PointPicked"/> brings the answer.</summary>
        void PickPoint(Point? location);
    }
}
