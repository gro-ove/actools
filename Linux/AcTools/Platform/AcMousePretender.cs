using AcTools.Utils.Helpers;

namespace AcTools.Processes {
    /// <summary>
    /// On Windows, this clicks AC’s Start/Continue buttons with simulated mouse input (Processes/AcMousePretender.cs).
    /// The game runs inside Wine on Linux, where that isn’t available yet, so the user clicks them.
    /// </summary>
    public static class AcMousePretender {
        public static void ClickStartButton() {
            AcToolsLogging.Write("Clicking AC’s Start button isn’t supported on Linux");
        }

        public static void ClickContinueButton() {
            AcToolsLogging.Write("Clicking AC’s Continue button isn’t supported on Linux");
        }
    }
}
