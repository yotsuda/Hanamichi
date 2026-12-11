using Hanamichi.Core.Cameras;
using Hanamichi.Core.Dances;

namespace Hanamichi.Core.Scenes;

/// <summary>
/// A hand at a frame, from what a Shosa clip has of it: the wrist (the `…Hand` joint) and the forearm (from the elbow).
/// The clip has no fingers, so the hand is put on as a person's hand roughly is (DESIGN.md 7.6): it goes on along the
/// forearm, the back of it up (the thumb toward <see cref="Up"/>), and a thing it holds is pinched by its edge between
/// the tips of the thumb and the first finger, at <see cref="Grip"/>.
/// </summary>
public readonly record struct Hand(Vec3 Wrist, Vec3 Along, Vec3 Up, Vec3 Front)
{
    /// <summary>From the wrist to where the tips of the thumb and the first finger meet when they pinch.</summary>
    public const double GripReach = 0.12;

    /// <summary>How far in from its edge a held thing is pinched.</summary>
    public const double GripDepth = 0.015;

    /// <summary>Where a held thing is pinched.</summary>
    public Vec3 Grip => Wrist + Along * GripReach;

    /// <summary>
    /// The hand of a `…Hand` joint (leftHand, rightHand) at a frame, or null for any other joint or a skeleton without
    /// the elbow and the shoulders.
    /// </summary>
    public static Hand? Of(Dance dance, DanceFigure figure, int joint, int frame)
    {
        string name = dance.Joints[joint];
        if (!name.EndsWith("Hand", StringComparison.Ordinal))
            return null;
        string side = name[..^"Hand".Length];
        int elbow = dance.JointIndex(side + "Elbow"), ls = dance.JointIndex("leftShoulder"), rs = dance.JointIndex("rightShoulder");
        if (elbow < 0 || ls < 0 || rs < 0)
            return null;
        var wrist = figure.Joint(frame, joint);
        var along = (wrist - figure.Joint(frame, elbow)).Normalized();
        if (along.Length < 0.5)
            return null;
        // The body's front, on the floor (its own +x is from the right shoulder to the left).
        var front = (figure.Joint(frame, ls) - figure.Joint(frame, rs)).Flat.Cross(Vec3.Up).Normalized();
        // The back of the hand up; for a forearm held up or down, toward the body's front.
        var up = Vec3.Up - along * along.Dot(Vec3.Up);
        if (up.Length < 0.3)
        {
            up = front - along * along.Dot(front);
            if (up.Length < 1e-6)
                up = new Vec3(0, 0, 1);
        }
        return new Hand(wrist, along, up.Normalized(), front);
    }

    /// <summary>
    /// Which way, round on the floor, a thing it holds lies: along the forearm as far as the forearm is level, toward the
    /// body's front as it hangs or is raised (a letter held down at the side hangs flat to the body's side).
    /// </summary>
    public double HeldYaw()
    {
        var lying = (Along.Flat + Front * 0.3).Normalized();
        if (lying.Length < 0.5)
            lying = Front;
        // A box's own +x (its across) is (cos yaw, 0, −sin yaw).
        return Math.Atan2(-lying.Z, lying.X) * 180 / Math.PI;
    }

    /// <summary>
    /// The middle of a held box of these half sizes and this yaw: out from the grip along the forearm, so that its edge
    /// is between the fingers (<see cref="GripDepth"/> of it in) and the rest of it beyond the hand.
    /// </summary>
    public Vec3 HeldCentre(double halfX, double halfY, double halfZ, double yaw)
    {
        var probe = new Box(Vec3.Zero, halfX, halfY, halfZ, yaw);
        double reach = Math.Abs(Along.Dot(probe.Across)) * halfX + Math.Abs(Along.Y) * halfY + Math.Abs(Along.Dot(probe.Front)) * halfZ;
        return Grip + Along * Math.Max(0, reach - GripDepth);
    }
}
