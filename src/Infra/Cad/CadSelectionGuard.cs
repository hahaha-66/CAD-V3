using System;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

namespace PureCS.Infra.Cad
{
    /// <summary>
    /// Shared selection-prompt guard helpers for interactive CAD commands.
    /// Clears stale pickfirst/implied selections before each selection step and
    /// standardizes PromptSelectionOptions safety flags across all 9 commands.
    /// </summary>
    public static class CadSelectionGuard
    {
        // V2 Source: src/autocut_sel_lisp.py:92 + src/autocut_align.py:114 (sssetfirst nil nil)
        public static void ClearImpliedSelection(Editor editor)
        {
            if (editor == null)
            {
                return;
            }
            try
            {
                editor.SetImpliedSelection(new ObjectId[0]);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "CadSelectionGuard: failed to clear implied selection: " +
                    ex.Message);
            }
        }

        // V2 Source: src/autobh_lisp.py:25-26 + src/autocut_sel_lisp.py (safe PromptSelectionOptions)
        public static PromptSelectionOptions CreateSelectionOptions(
            string messageForAdding)
        {
            return CreateSelectionOptions(messageForAdding, null);
        }

        // V2 Source: src/autobh_lisp.py:25-26 + src/autocut_sel_lisp.py (safe PromptSelectionOptions)
        public static PromptSelectionOptions CreateSelectionOptions(
            string messageForAdding,
            string messageForRemoval)
        {
            PromptSelectionOptions options = new PromptSelectionOptions();
            options.AllowDuplicates = false;
            options.AllowSubSelections = false;
            options.ForceSubSelections = false;
            options.RejectObjectsFromNonCurrentSpace = true;
            options.RejectPaperspaceViewport = true;
            options.RejectObjectsOnLockedLayers = true;

            if (!string.IsNullOrEmpty(messageForAdding))
            {
                options.MessageForAdding = messageForAdding.StartsWith("\n", StringComparison.Ordinal)
                    ? messageForAdding
                    : "\n" + messageForAdding;
            }
            if (!string.IsNullOrEmpty(messageForRemoval))
            {
                options.MessageForRemoval = messageForRemoval.StartsWith("\n", StringComparison.Ordinal)
                    ? messageForRemoval
                    : "\n" + messageForRemoval;
            }
            return options;
        }
    }
}
