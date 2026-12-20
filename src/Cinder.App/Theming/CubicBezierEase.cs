using System.Windows.Media.Animation;

namespace Cinder.App.Theming;

// A CSS-style cubic-bezier(x1, y1, x2, y2) timing curve from (0,0) to (1,1), so the motion tokens
// match docs/theme.md exactly. Immutable and not a Freezable: one instance is safely shared by
// every animation, template and thread.
public sealed class CubicBezierEase : IEasingFunction
{
    private const int NewtonIterations = 8;
    private const double Precision = 1e-7;

    private readonly double _x1;
    private readonly double _y1;
    private readonly double _x2;
    private readonly double _y2;

    public CubicBezierEase(double x1, double y1, double x2, double y2)
    {
        // Outside [0, 1] the curve's x would not be monotonic and progress would run backwards.
        ArgumentOutOfRangeException.ThrowIfLessThan(x1, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x1, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(x2, 0);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(x2, 1);
        (_x1, _y1, _x2, _y2) = (x1, y1, x2, y2);
    }

    public double Ease(double normalizedTime)
    {
        if (normalizedTime <= 0)
            return 0;
        if (normalizedTime >= 1)
            return 1;
        return Coordinate(ParameterForX(normalizedTime), _y1, _y2);
    }

    // The curve parameter whose x is the given time: Newton's method, with bisection as the fallback
    // where the slope is too flat to converge.
    private double ParameterForX(double x)
    {
        var u = x;
        for (var i = 0; i < NewtonIterations; i++)
        {
            var error = Coordinate(u, _x1, _x2) - x;
            if (Math.Abs(error) < Precision)
                return u;
            var slope = Slope(u, _x1, _x2);
            if (Math.Abs(slope) < 1e-6)
                break;
            u -= error / slope;
        }

        double low = 0, high = 1;
        u = x;
        while (high - low > Precision)
        {
            var value = Coordinate(u, _x1, _x2);
            if (Math.Abs(value - x) < Precision)
                break;
            if (value < x)
                low = u;
            else
                high = u;
            u = (low + high) / 2;
        }
        return u;
    }

    // One coordinate of the curve at parameter u, with the end points fixed at 0 and 1.
    private static double Coordinate(double u, double p1, double p2)
    {
        var v = 1 - u;
        return 3 * v * v * u * p1 + 3 * v * u * u * p2 + u * u * u;
    }

    private static double Slope(double u, double p1, double p2)
    {
        var v = 1 - u;
        return 3 * v * v * p1 + 6 * v * u * (p2 - p1) + 3 * u * u * (1 - p2);
    }
}
