using AcManager.Pages.Dialogs;
using FirstFloor.ModernUI.Dialogs;

namespace AcManager.Tools.AcErrors {
    public class AcErrorFixer : IAcErrorFixer {
        async void IAcErrorFixer.Run(AcError error) {
            AcErrorSolutionSelector selector;
            using (WaitingDialog.Create(AppStrings.Code_a5c7f83b)) {
                selector = await AcErrorSolutionSelector.Create(error);
            }

            selector.ShowDialog();
        }
    }
}