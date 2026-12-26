namespace FirstFloor.ModernUI.Windows {
    // Same interface as in Windows/DragPreview.cs, which is WPF-only otherwise.
    public interface IDraggable {
        string DraggableFormat { get; }
    }
}
