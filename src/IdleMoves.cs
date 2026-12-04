using System;
using System.Windows;

// Local motion on the original artwork. The desk and paws remain anchored below the chest.
internal sealed class IdleMoves
{
    private string current = "None";
    private bool active;
    private int earSide = 1, tiltSide = -1;
    private double earSin, earCosDelta;
    private double headTurn, headX, headY, chestX, chestY, flank;

    private static double Smooth(double from, double to, double x)
    {
        double t = Math.Max(0, Math.Min(1, (x - from) / (to - from)));
        return t * t * (3 - 2 * t);
    }

    internal void Set(string move, double progress)
    {
        if (move != current)
        {
            if (move == "EarFlick") earSide = -earSide;
            if (move == "HeadTilt") tiltSide = -tiltSide;
            current = move;
        }
        double p = progress;
        active = move != "None" && p > 0 && p < 1;
        if (!active) return;

        headTurn = headX = headY = chestX = chestY = flank = 0;
        switch (move)
        {
            case "EarFlick":
                // A quick outward twitch, then a smaller rebound about the base of one ear.
                double flick = Smooth(0, .21, p) - 1.32 * Smooth(.23, .54, p) + .32 * Smooth(.55, 1, p);
                double angle = earSide * .38 * flick;
                earSin = Math.Sin(angle);
                earCosDelta = Math.Cos(angle) - 1;
                break;
            case "HeadTilt":
                double tilt = Smooth(0, .32, p) * (1 - Smooth(.66, 1, p));
                headTurn = tiltSide * .145 * tilt;
                headX = tiltSide * .006 * tilt;
                headY = .006 * tilt;
                chestX = -tiltSide * .004 * tilt;
                break;
            case "Stretch":
                // Dip first, then lift the head and open the chest before easing back.
                double dip = Smooth(0, .15, p) * (1 - Smooth(.15, .38, p));
                double lift = Smooth(.16, .50, p) * (1 - Smooth(.68, 1, p));
                headY = .018 * dip - .028 * lift;
                chestY = .008 * dip - .015 * lift;
                flank = .064 * lift - .015 * dip;
                break;
            case "HeadShake":
            case "BodyShake":
                bool fullBody = move == "BodyShake";
                double envelope = Smooth(0, .16, p) * (1 - Smooth(.56, 1, p));
                double phase = 2 * Math.PI * (fullBody ? 3.05 : 2.10) * p;
                double head = envelope * Math.Sin(phase);
                double shoulder = envelope * Math.Sin(phase - (fullBody ? 1.55 : .62));
                headTurn = head * (fullBody ? .115 : .155);
                headX = head * (fullBody ? .008 : .014);
                headY = fullBody ? -.008 * envelope * (1 - Math.Cos(2 * phase)) : -.003 * envelope;
                chestX = shoulder * (fullBody ? .038 : .006);
                chestY = shoulder * (fullBody ? .008 : .001);
                flank = fullBody ? .021 * envelope * Math.Sin(phase - 2.30) : 0;
                break;
            default:
                active = false;
                break;
        }
    }

    internal Vector Offset(Point uv)
    {
        if (!active || uv.Y >= .64) return new Vector();
        double side = uv.X - .54;
        if (current == "EarFlick")
        {
            double outward = earSide * side;
            double weight = Smooth(.055, .135, outward) * (1 - Smooth(.23, .33, outward)) *
                            Smooth(0, .035, uv.Y) * (1 - Smooth(.115, .205, uv.Y));
            double x = side - earSide * .154, y = uv.Y - .187;
            return new Vector(weight * (earCosDelta * x - earSin * y),
                              weight * (earSin * x + earCosDelta * y));
        }
        double head = 1 - Smooth(.23, .55, uv.Y);
        double chest = 1 - Smooth(.38, .64, uv.Y);
        double tailAnchor = 1 - Smooth(.40, .57, uv.Y) * (1 - Smooth(.23, .36, uv.X));
        double body = Smooth(.05, .22, uv.X) * (1 - Smooth(.86, .97, uv.X)) * tailAnchor;
        double dx = head * (headX - headTurn * (uv.Y - .42)) + chest * chestX + flank * side * chest;
        double dy = head * (headY + headTurn * side) + chest * chestY;
        return new Vector(body * dx, body * dy * Smooth(0, .075, uv.Y));
    }
}
