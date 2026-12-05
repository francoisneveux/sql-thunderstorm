namespace SqlThunderstorm.Web.Models.Shared
{
    /// <summary>
    /// Drag handle of a resizable side panel (<c>Views/Shared/_PanelResizer.cshtml</c>, wired by
    /// <c>initPanelResizers()</c> in <c>sqlthunderstorm.js</c>), rendered right after the panel <c>#{Name}-panel</c>.
    /// The width is kept in localStorage <c>sqlthunderstorm.panelWidth.{Name}</c> and applied as the CSS variable
    /// <c>--qs-panel-width-{Name}</c> of the document, read by the panel's CSS.
    /// </summary>
    public class PanelResizerViewModel
    {
        /// <summary>Short name of the panel (<c>files</c>, <c>history</c>…): its id is <c>{Name}-panel</c>.</summary>
        public required string Name { get; init; }

        /// <summary>What is resized, already translated, for the accessible name ("Resize the {Label}").</summary>
        public required string Label { get; init; }
    }
}
