// Copyright (c) 2026 FoxCouncil & Contributors - https://github.com/FoxCouncil/NAPLPS

using SixLabors.ImageSharp.Drawing.Processing;
using SixLabors.ImageSharp.Processing;
using PointF = SixLabors.ImageSharp.PointF;

namespace NAPLPS.Drawing;

public class DrawableRectangleOutlined : Drawable, IDrawable
{
    private readonly RectangleOutlinedCommand _command;

    public DrawableRectangleOutlined(RectangleOutlinedCommand command) : base(command)
    {
        _command = command;
    }

    public void Draw(Image<Rgba32> image, NaplpsState state, Size size)
    {
        var startPoint = _command.Points.FirstOrDefault();
        var dimensions = _command.Dimensions;

        var (x1, y1, x2, y2) = NaplpsUtils.ConvertRectToScreen(
            size,
            startPoint.X,
            startPoint.Y,
            dimensions.X,
            dimensions.Y
        );

        var (brush, pen) = GetBrushAndPenFromFillableCommand(size, state);

        // Authentic mode: the device draws the outline as four lines with the logical pel, the
        // same as the set-and-outline rectangle (see DrawableRectangleSetOutlined).
        if (Options.AuthenticGeometry && _command.Texture.LineTexture == NaplpsTexture.LineTextures.Solid)
        {
            var (dxMin, dxMax, dyMin, dyMax, _, _) = GetDashPel(size);
            var outlineColor = GetOutlineColor();
            var tl = new PointF(x1, y1);
            var tr = new PointF(x2, y1);
            var br = new PointF(x2, y2);
            var bl = new PointF(x1, y2);

            DrawableLine.PlotSweptPelLine(image, tl, tr, dxMin, dxMax, dyMin, dyMax, outlineColor);
            DrawableLine.PlotSweptPelLine(image, tr, br, dxMin, dxMax, dyMin, dyMax, outlineColor);
            DrawableLine.PlotSweptPelLine(image, br, bl, dxMin, dxMax, dyMin, dyMax, outlineColor);
            DrawableLine.PlotSweptPelLine(image, bl, tl, dxMin, dxMax, dyMin, dyMax, outlineColor);

            return;
        }

        float outlineWidth = GetPenWidth(size);
        // Inset by half pen width so the stroke falls entirely inside the boundary,
        // matching PP3's Bresenham line drawing which places pixels AT the boundary.
        float inset = outlineWidth / 2f;
        var rect = new RectangularPolygon(
            new PointF(x1 + inset, y1 + inset),
            new PointF(x2 - inset, y2 - inset));

        var outlinePen = GetTexturedPen(GetOutlineColor(), outlineWidth);

        image.Mutate(x => x.Draw(FillOptions(), outlinePen, rect));
    }
}
