using System.Windows;

internal static class KeyPositions
{
    internal static bool TryLetter(int virtualKey, out Point position, out Pose paw)
    {
        if (KeyboardDeck.TryLetterPosition(virtualKey, out position))
        {
            // The cat faces the viewer, so its left forepaw is on the viewer's right.
            paw = "QWERTASDFGZXCVB".IndexOf((char)virtualKey) >= 0 ? Pose.Right : Pose.Left;
            return true;
        }
        paw = Pose.Idle;
        return false;
    }
}
