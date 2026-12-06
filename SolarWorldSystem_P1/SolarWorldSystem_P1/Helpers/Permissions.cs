using System;

namespace SolarWorldERP.Helpers
{
    /// <summary>
    /// The ONE place that says what each role may open and do in the screens (menus, buttons).
    /// The rules match the guards that already exist in the services:
    ///   - PurchasingService.Approve / Reject  -> Owner only
    ///   - everything else in purchasing       -> Owner and Staff
    /// Roles come from Session.Role: "Owner", "Staff" or "Driver".
    /// </summary>
    public static class Permissions
    {
        private static bool IsOwner { get { return Session.Role == "Owner"; } }
        private static bool IsStaff { get { return Session.Role == "Staff"; } }

        /// <summary>True when the logged-in user is the driver (used to show the simple pickup card).</summary>
        public static bool IsDriver { get { return Session.Role == "Driver"; } }

        /// <summary>
        /// false (default) = staff PREPARE purchase orders (create a draft, submit it, manage suppliers, cancel)
        ///                   and the owner DECIDES (approve or reject). This is how the system works today.
        /// true            = staff can only LOOK at purchasing and follow up suppliers. Turning this on also needs the
        ///                   small edits to PurchasingService and frmPurchasing listed in the chat.
        /// </summary>
        public static bool StaffPurchasingViewOnly = false;

        // ----- Which menu items a role sees -----
        public static bool CanOpenInbox { get { return IsOwner || IsStaff; } }
        public static bool CanOpenRequests { get { return IsOwner || IsStaff; } }
        public static bool CanOpenPurchasing { get { return IsOwner || IsStaff; } }
        public static bool CanOpenDelivery { get { return true; } }   // owner, staff and driver
        public static bool CanOpenInventory { get { return IsOwner || IsStaff; } }

        // ----- What a role may DO elsewhere -----
        /// <summary>Shows the "+ New request" button in the inbox. Staff create requests; the owner approves them.</summary>
        public static bool CanCreateRequisition { get { return IsStaff; } }

        /// <summary>See and fix requisitions the owner returned for revision. Staff.</summary>
        public static bool CanReviseRequisition { get { return IsStaff; } }

        /// <summary>Mark a pickup as picked up or delivered. The driver does these steps.</summary>
        public static bool CanDoPickups { get { return IsDriver; } }

        /// <summary>Add or change stock items (name, unit, tag, reorder point ...).</summary>
        public static bool CanEditItems { get { return IsOwner || IsStaff; } }

        /// <summary>Cancel a pickup the driver has not started.</summary>
        public static bool CanCancelPickup { get { return IsOwner || IsStaff; } }

        /// <summary>Go to the receiving report for goods the driver delivered.</summary>
        public static bool CanReceiveGoods { get { return IsOwner || IsStaff; } }

        /// <summary>Approve, reject or return a submitted requisition. The owner only.</summary>
        public static bool CanApproveRequisitions { get { return IsOwner; } }

        /// <summary>Cancel a submitted requisition (staff). The owner rejects instead.</summary>
        public static bool CanCancelRequisition { get { return IsStaff; } }

        /// <summary>Release approved items to the requester and deduct the stock.</summary>
        public static bool CanReleaseItems { get { return IsOwner || IsStaff; } }

        // ----- What a role may DO inside Purchasing -----
        /// <summary>Create a draft PO, submit it for approval, add or edit suppliers, cancel an order.</summary>
        public static bool CanPreparePurchaseOrders { get { return IsOwner || (IsStaff && !StaffPurchasingViewOnly); } }

        /// <summary>Approve or reject a PO. The owner only.</summary>
        public static bool CanApprovePurchaseOrders { get { return IsOwner; } }

        /// <summary>Mark a supplier payment as paid (manual owner task).</summary>
        public static bool CanMarkPaid { get { return IsOwner; } }

        /// <summary>Manage the supplier list and supplier item prices.</summary>
        public static bool CanManageSuppliers { get { return IsOwner || (IsStaff && !StaffPurchasingViewOnly); } }

        /// <summary>Send the driver again for a balance or a replacement.</summary>
        public static bool CanFollowUpSupplier { get { return IsOwner || IsStaff; } }

        /// <summary>True when the logged-in user sees Purchasing without its preparing buttons.</summary>
        public static bool PurchasingIsViewOnly { get { return IsStaff && StaffPurchasingViewOnly; } }

        /// <summary>
        /// Optional guard for services that do not have their own role check yet.
        /// (PurchasingService, DeliveryService, RequisitionService and InventoryService already have RequireRole.)
        /// </summary>
        public static void Require(bool allowed, string action)
        {
            if (!allowed)
                throw new UnauthorizedAccessException("Your role (" + Session.Role + ") is not allowed to " + action + ".");
        }
    }
}