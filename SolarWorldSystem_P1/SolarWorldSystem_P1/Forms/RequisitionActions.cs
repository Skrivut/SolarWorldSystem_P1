using System;
using System.Collections.Generic;
using System.Windows.Forms;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// Decides which buttons a requisition document gets (approve, reject, cancel, release ...) and what they do.
    /// It follows the same rules as the Inbox: the buttons come from Permissions, and every action
    /// calls an existing service method, which still checks the role itself.
    /// </summary>
    internal class RequisitionActions
    {
        private readonly IWin32Window _owner;
        private readonly RequisitionService _requisitions = new RequisitionService();
        private readonly InventoryService _inventory = new InventoryService();

        /// <summary>A short success message for the screen to show after an action ("RF-2026-0003 approved.").</summary>
        public string Notice { get; set; }

        public RequisitionActions(IWin32Window owner) { _owner = owner; }

        /// <summary>The buttons for one requisition, based on its status.</summary>
        public List<ActionDef> For(RfDocument doc)
        {
            var list = new List<ActionDef>();
            int id = doc.RfId;
            string no = doc.RfNumber;

            switch (doc.Status)
            {
                case "Submitted":
                    if (Permissions.CanApproveRequisitions)
                    {
                        list.Add(Act("Reject", "danger", () => AskReason("Reject " + no, "Why is this requisition rejected? Staff will see the reason.",
                            r => { _requisitions.Reject(id, r); Notice = no + " rejected."; })));
                        list.Add(Act("Return for revision", "ghost", () => AskReason("Return " + no, "What should staff change? They will see this note.",
                            r => { _requisitions.ReturnForRevision(id, r); Notice = no + " returned for revision."; })));
                        list.Add(Act("Approve", "primary", () => Confirm("Approve " + no + "?",
                            () => { _requisitions.Approve(id); Notice = no + " approved."; })));
                    }
                    else if (Permissions.CanCancelRequisition)
                    {
                        list.Add(Act("Cancel request", "danger", () => Confirm("Cancel " + no + "? Reserved stock will be released.",
                            () => { _requisitions.Cancel(id); Notice = no + " cancelled."; })));
                    }
                    break;

                case "ReturnedForRevision":
                    if (Permissions.CanReviseRequisition)
                    {
                        list.Add(Act("Cancel request", "danger", () => Confirm("Cancel " + no + "? It will be closed.",
                            () => { _requisitions.Cancel(id); Notice = no + " cancelled."; })));
                        list.Add(Act("Revise & resubmit", "primary", () =>
                        {
                            using (var form = new frmNewRequest(id))
                                return form.ShowDialog(_owner) == DialogResult.OK;
                        }));
                    }
                    break;

                case "Approved":
                case "PendingFulfillment":
                    // With a shortage, free stock can be reserved for it as it arrives.
                    if (doc.TotalShortage > 0 && Permissions.CanReleaseItems)
                        list.Add(Act("Reserve stock", "ghost", () =>
                        {
                            int reserved = _requisitions.ReserveShortage(id);
                            Notice = reserved > 0 ? reserved + " unit(s) reserved for " + no + "." : "No free stock is available for the shortage of " + no + " yet.";
                            return true;
                        }));
                    // Only when nothing is short can the items be released.
                    if (doc.TotalShortage == 0 && Permissions.CanReleaseItems)
                        list.Add(Act("Confirm release", "primary", () => Confirm("Release the items for " + no + " and deduct them from stock?",
                            () => { _inventory.IssueRequisition(id); Notice = "Items released for " + no + "."; })));
                    break;
            }
            return list;
        }

        private static ActionDef Act(string text, string style, Func<bool> run)
        {
            return new ActionDef { Text = text, Style = style, Run = run };
        }

        private bool Confirm(string question, Action doIt)
        {
            if (MessageBox.Show(_owner, question, "SolarWorld ERP", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return false;
            doIt();
            return true;
        }

        private bool AskReason(string title, string prompt, Action<string> doIt)
        {
            string reason = ReasonDialog.Ask(_owner, title, prompt);
            if (reason == null) return false;
            doIt(reason);
            return true;
        }
    }
}