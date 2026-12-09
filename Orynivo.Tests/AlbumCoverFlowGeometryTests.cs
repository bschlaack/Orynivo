using Avalonia;
using Orynivo.Controls;
using Xunit;

namespace Orynivo.Tests;

/// <summary>Verifies the actual projective cover-flow matrices without creating UI controls.</summary>
public sealed class AlbumCoverFlowGeometryTests
{
    // Avalonia Matrix.Transform uses float SIMD on some target architectures.
    // A thousandth of a logical pixel allows that arithmetic without hiding
    // meaningful geometry, symmetry or inverse-pointer mapping errors.
    private const double PixelTolerance = 0.001;

    /// <summary>Side covers have perspective and every projected point maps back to its card.</summary>
    /// <param name="offset">Continuous position relative to the selected album.</param>
    [Theory]
    [InlineData(-4)]
    [InlineData(-1)]
    [InlineData(-0.5)]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(4)]
    public void Projection_IsFiniteInvertibleAndMapsPointerCoordinates(double offset)
    {
        var size = new Size(180, 300);
        var matrix = AlbumCoverFlowGeometry.CreateProjection(offset, size, new Point(500, 220), 1);
        Assert.Equal(offset != 0, matrix.ContainsPerspective());
        Assert.True(matrix.TryInvert(out var inverse));
        var points = new[] { new Point(0, 0), new Point(180, 0), new Point(0, 300),
            new Point(180, 300), new Point(90, 150), new Point(37, 241) };
        var bounds = AlbumCoverFlowGeometry.ProjectBounds(matrix, size);
        Assert.True(double.IsFinite(bounds.X) && double.IsFinite(bounds.Y) &&
            double.IsFinite(bounds.Width) && double.IsFinite(bounds.Height));
        Assert.True(bounds.Width > 0 && bounds.Height > 0);
        foreach (var point in points)
        {
            var projected = matrix.Transform(point);
            Assert.True(double.IsFinite(projected.X) && double.IsFinite(projected.Y));
            var restored = inverse.Transform(projected);
            Assert.InRange(Math.Abs(point.X - restored.X), 0, PixelTolerance);
            Assert.InRange(Math.Abs(point.Y - restored.Y), 0, PixelTolerance);
            Assert.InRange(projected.X, bounds.Left - 0.000001, bounds.Right + 0.000001);
            Assert.InRange(projected.Y, bounds.Top - 0.000001, bounds.Bottom + 0.000001);
        }
        var outside = inverse.Transform(matrix.Transform(new Point(-20, 150)));
        Assert.True(outside.X < 0);
    }

    /// <summary>The selected album is centered, front-facing and lifted above its side neighbors.</summary>
    [Fact]
    public void Projection_CenterIsFrontFacingLiftedAndLarger()
    {
        var size = new Size(180, 300);
        var center = new Point(500, 220);
        var frontMatrix = AlbumCoverFlowGeometry.CreateProjection(0, size, center, 1);
        var leftMatrix = AlbumCoverFlowGeometry.CreateProjection(-1, size, center, 1);
        var rightMatrix = AlbumCoverFlowGeometry.CreateProjection(1, size, center, 1);
        var front = AlbumCoverFlowGeometry.ProjectBounds(frontMatrix, size);
        var left = AlbumCoverFlowGeometry.ProjectBounds(leftMatrix, size);
        var right = AlbumCoverFlowGeometry.ProjectBounds(rightMatrix, size);

        Assert.False(frontMatrix.ContainsPerspective());
        Assert.InRange(Math.Abs(center.X - front.Center.X), 0, PixelTolerance);
        Assert.True(left.Center.X < front.Center.X && front.Center.X < right.Center.X);
        Assert.True(front.Top < left.Top && front.Top < right.Top);
        Assert.True(front.Width > left.Width && front.Width > right.Width);
        Assert.InRange(Math.Abs(left.Width - right.Width), 0, PixelTolerance);
        var leftTopEdge = leftMatrix.Transform(new Point(180, 0)).Y - leftMatrix.Transform(default).Y;
        var rightTopEdge = rightMatrix.Transform(new Point(180, 0)).Y - rightMatrix.Transform(default).Y;
        Assert.True(Math.Abs(leftTopEdge) > 0.1 && leftTopEdge * rightTopEdge < 0);
    }

    /// <summary>Intermediate poses change position, lift and perspective continuously.</summary>
    [Fact]
    public void Projection_IntermediatePoseIsContinuousInEveryDimension()
    {
        var size = new Size(180, 300);
        var viewport = new Point(500, 220);
        var from = AlbumCoverFlowGeometry.CreateProjection(0, size, viewport, 1);
        var middle = AlbumCoverFlowGeometry.CreateProjection(0.5, size, viewport, 1);
        var to = AlbumCoverFlowGeometry.CreateProjection(1, size, viewport, 1);
        var origin = new Point(90, 150);
        var first = from.Transform(origin);
        var halfway = middle.Transform(origin);
        var last = to.Transform(origin);
        Assert.InRange(halfway.X, Math.Min(first.X, last.X) + 0.01, Math.Max(first.X, last.X) - 0.01);
        Assert.InRange(halfway.Y, Math.Min(first.Y, last.Y) + 0.01, Math.Max(first.Y, last.Y) - 0.01);
        Assert.True(middle.ContainsPerspective());
        Assert.NotEqual(from.M13, middle.M13);
        Assert.NotEqual(to.M13, middle.M13);
        var nearby = AlbumCoverFlowGeometry.CreateProjection(0.500001, size, viewport, 1);
        foreach (var point in new[] { default(Point), new Point(180, 300) })
        {
            var before = middle.Transform(point);
            var after = nearby.Transform(point);
            Assert.InRange(Math.Abs(after.X - before.X), 0, 0.01);
            Assert.InRange(Math.Abs(after.Y - before.Y), 0, 0.01);
        }
    }

    /// <summary>Responsive density increases within a symmetric maximum of nine cards.</summary>
    [Fact]
    public void VisibleCount_AdaptsToViewportWithoutExceedingNine()
    {
        var counts = new[] { 250d, 800d, 1500d, 3300d }
            .Select(AlbumCoverFlowGeometry.GetVisibleCount).ToArray();
        Assert.All(counts, count => Assert.True(count is >= 1 and <= 9 && count % 2 == 1));
        Assert.Equal(counts.Order().ToArray(), counts);
        Assert.True(counts[0] < counts[^1]);
        Assert.Equal(9, counts[^1]);
    }

    /// <summary>Two unique album planes repeat every two slots and preserve inverse pointer mapping.</summary>
    /// <param name="offset">A position sampled on the complete two-album rail.</param>
    [Theory]
    [InlineData(-2)]
    [InlineData(-1.5)]
    [InlineData(-1)]
    [InlineData(-0.5)]
    [InlineData(0)]
    [InlineData(0.5)]
    [InlineData(1)]
    [InlineData(1.5)]
    [InlineData(2)]
    public void PairProjection_IsPeriodicFiniteAndInvertible(double offset)
    {
        var size = new Size(180, 300);
        var center = new Point(500, 220);
        var current = AlbumCoverFlowGeometry.CreatePairProjection(offset, size, center, 1);
        var previous = AlbumCoverFlowGeometry.CreatePairProjection(offset - 2, size, center, 1);
        var next = AlbumCoverFlowGeometry.CreatePairProjection(offset + 2, size, center, 1);
        Assert.True(current.TryInvert(out var inverse));
        var currentBounds = AlbumCoverFlowGeometry.ProjectBounds(current, size);
        foreach (var matrix in new[] { previous, current, next })
        {
            var bounds = AlbumCoverFlowGeometry.ProjectBounds(matrix, size);
            Assert.True(double.IsFinite(bounds.X) && double.IsFinite(bounds.Y) &&
                double.IsFinite(bounds.Width) && double.IsFinite(bounds.Height));
            Assert.InRange(Math.Abs(bounds.X - currentBounds.X), 0, PixelTolerance);
            Assert.InRange(Math.Abs(bounds.Y - currentBounds.Y), 0, PixelTolerance);
            Assert.InRange(Math.Abs(bounds.Width - currentBounds.Width), 0, PixelTolerance);
            Assert.InRange(Math.Abs(bounds.Height - currentBounds.Height), 0, PixelTolerance);
        }
        foreach (var point in new[] { default(Point), new Point(180, 0), new Point(0, 300),
                     new Point(180, 300), new Point(37, 241) })
        {
            var projected = current.Transform(point);
            Assert.True(double.IsFinite(projected.X) && double.IsFinite(projected.Y));
            var restored = inverse.Transform(projected);
            Assert.InRange(Math.Abs(restored.X - point.X), 0, PixelTolerance);
            Assert.InRange(Math.Abs(restored.Y - point.Y), 0, PixelTolerance);
            Assert.InRange(Math.Abs(previous.Transform(point).X - projected.X), 0, PixelTolerance);
            Assert.InRange(Math.Abs(next.Transform(point).Y - projected.Y), 0, PixelTolerance);
        }
    }

    /// <summary>The two-album wrap seam changes continuously rather than snapping an outgoing cover.</summary>
    [Fact]
    public void PairProjection_WrapSeamIsContinuous()
    {
        var size = new Size(180, 300);
        var center = new Point(500, 220);
        foreach (var seam in new[] { -2d, -1d, 0d, 1d, 2d })
        {
            var before = AlbumCoverFlowGeometry.CreatePairProjection(seam - 0.000001, size, center, 1);
            var after = AlbumCoverFlowGeometry.CreatePairProjection(seam + 0.000001, size, center, 1);
            foreach (var point in new[] { default(Point), new Point(180, 300) })
            {
                Assert.InRange(Math.Abs(before.Transform(point).X - after.Transform(point).X), 0, 0.01);
                Assert.InRange(Math.Abs(before.Transform(point).Y - after.Transform(point).Y), 0, 0.01);
            }
        }
    }
}
