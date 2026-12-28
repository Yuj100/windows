namespace Servera.Core.Map;

/// <summary>A curve of motion, as CSS's <c>cubic-bezier</c>.</summary>
public readonly record struct Curve(double X1, double Y1, double X2, double Y2)
{
    /// <summary><c>--ease-out-soft</c> of the dashboard.</summary>
    public static readonly Curve OutSoft = new(0.22, 1, 0.36, 1);

    public double At(double t)
    {
        if (t <= 0) return 0;
        if (t >= 1) return 1;
        double low = 0, high = 1;
        for (var i = 0; i < 30; i++)
        {
            var mid = (low + high) / 2;
            if (Bezier(X1, X2, mid) < t) low = mid; else high = mid;
        }
        return Bezier(Y1, Y2, (low + high) / 2);
    }

    private static double Bezier(double a, double b, double t) => 3 * (1 - t) * (1 - t) * t * a + 3 * (1 - t) * t * t * b + t * t * t;
}
