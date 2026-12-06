using SolarWorldERP.Data;
using SolarWorldERP.Helpers;
using SolarWorldERP.Models;
using System;
using System.Collections.Generic;
using System.Data.Linq;
using System.Linq;
using System.Transactions;

namespace SolarWorldERP.Services
{
    /// <summary>
    /// Display row for the Inventory grid, combining database columns with calculated availability and alert flags.
    /// </summary>
    public class InventoryItemRow
    {
        public int ItemId { get; set; }
        public string ItemCode { get; set; }
        public string ItemName { get; set; }
        public string Unit { get; set; }
        public string StockTag { get; set; }
        public int QtyOnHand { get; set; }
        public int QtyReserved { get; set; }
        public int QtyIncoming { get; set; }
        public int QtyAvailable { get; set; }
        public bool IsScarce { get; set; }
        public int ReorderPoint { get; set; }
        public int MaxStockLevel { get; set; }
        public bool IsLowStock { get; set; }
    }

    /// <summary>Outcome of releasing an RF: the signed issuance slip number and any auto-drafted replenishment POs.</summary>
    public class IssueResult
    {
        public string IsNumber { get; set; }
        public List<string> ReplenishmentPos { get; set; } = new List<string>();
    }

    /// <summary>
    /// Business logic for viewing, searching, and managing inventory stock levels.
    /// </summary>
    public class InventoryService
    {
        /// <summary>
        /// Returns all inventory items, optionally filtered by StockTag ("Project", "ForSale", or null/empty for all),
        /// search text (matches ItemCode or ItemName), and low-stock-only flag.
        /// </summary>
        public List<InventoryItemRow> GetItems(string stockTag = null, string searchText = null, bool lowStockOnly = false)
        {
            using (var db = new ErpDataContext())
            {
                IQueryable<Item> query = db.Items;

                if (!string.IsNullOrWhiteSpace(stockTag) && stockTag != "All")
                {
                    query = query.Where(i => i.StockTag == stockTag);
                }

                if (!string.IsNullOrWhiteSpace(searchText))
                {
                    string term = searchText.Trim().ToLower();
                    query = query.Where(i => i.ItemCode.ToLower().Contains(term) ||
                                             i.ItemName.ToLower().Contains(term));
                }

                var rows = query
                    .OrderBy(i => i.ItemName)
                    .Select(i => new InventoryItemRow
                    {
                        ItemId = i.ItemId,
                        ItemCode = i.ItemCode,
                        ItemName = i.ItemName,
                        Unit = i.Unit,
                        StockTag = i.StockTag,
                        QtyOnHand = i.QtyOnHand,
                        QtyReserved = i.QtyReserved,
                        QtyAvailable = Math.Max(0, i.QtyOnHand - i.QtyReserved),
                        IsScarce = i.IsScarce,
                        ReorderPoint = i.ReorderPoint,
                        MaxStockLevel = i.MaxStockLevel,
                        IsLowStock = (i.QtyOnHand - i.QtyReserved) <= i.ReorderPoint
                    })
                    .ToList();

                if (lowStockOnly)
                {
                    rows = rows.Where(r => r.IsLowStock).ToList();
                }

                return rows;
            }
        }

        /// <summary>
        /// Returns a single item by ID, or throws if not found.
        /// </summary>
        public Item GetItemById(int itemId)
        {
            using (var db = new ErpDataContext())
            {
                var item = db.Items.SingleOrDefault(i => i.ItemId == itemId);
                if (item == null)
                    throw new InvalidOperationException("Inventory item not found.");
                return item;
            }
        }

        /// <summary>
        /// Returns all items currently at or below their reorder point (used for low-stock alerts).
        /// </summary>
        public List<InventoryItemRow> GetLowStockItems()
        {
            return GetItems(lowStockOnly: true);
        }

        /// <summary>
        /// Creates a new inventory item (itemId == 0) or updates an existing item's catalog settings (itemId > 0).
        /// For existing items, QtyOnHand and QtyReserved are preserved so stock movements stay controlled.
        /// </summary>
        public void SaveItem(
            int itemId,
            string itemCode,
            string itemName,
            string unit,
            string stockTag,
            int initialQtyOnHand,
            bool isScarce,
            int reorderPoint,
            int maxStockLevel)
        {
            RequireRole("Staff", "Owner");

            if (string.IsNullOrWhiteSpace(itemCode))
                throw new ArgumentException("Item code is required.");
            if (string.IsNullOrWhiteSpace(itemName))
                throw new ArgumentException("Item name is required.");
            if (string.IsNullOrWhiteSpace(unit))
                throw new ArgumentException("Unit is required.");
            if (stockTag != "Project" && stockTag != "ForSale")
                throw new ArgumentException("Stock tag must be Project or ForSale.");
            if (initialQtyOnHand < 0)
                throw new ArgumentException("Initial quantity cannot be negative.");
            if (reorderPoint < 0 || maxStockLevel < 0)
                throw new ArgumentException("Reorder point and max stock level cannot be negative.");
            if (isScarce && maxStockLevel <= reorderPoint)
                throw new ArgumentException("For scarce items, Max Stock Level must be greater than Reorder Point.");

            string cleanCode = itemCode.Trim().ToUpper();
            string cleanName = itemName.Trim();
            string cleanUnit = unit.Trim();

            var options = new TransactionOptions { IsolationLevel = System.Transactions.IsolationLevel.Serializable };
            try
            {
                using (var scope = new TransactionScope(TransactionScopeOption.Required, options))
                using (var db = new ErpDataContext())
                {
                    bool duplicateCode = db.Items.Any(i => i.ItemCode.ToLower() == cleanCode.ToLower() && i.ItemId != itemId);
                    if (duplicateCode)
                        throw new InvalidOperationException("Item code '" + cleanCode + "' already exists.");

                    if (itemId == 0)
                    {
                        var newItem = new Item
                        {
                            ItemCode = cleanCode,
                            ItemName = cleanName,
                            Unit = cleanUnit,
                            StockTag = stockTag,
                            QtyOnHand = initialQtyOnHand,
                            QtyReserved = 0,
                            IsScarce = isScarce,
                            ReorderPoint = reorderPoint,
                            MaxStockLevel = maxStockLevel
                        };
                        db.Items.InsertOnSubmit(newItem);
                    }
                    else
                    {
                        var existing = db.Items.SingleOrDefault(i => i.ItemId == itemId);
                        if (existing == null)
                            throw new InvalidOperationException("Item not found.");

                        if (existing.QtyReserved > 0 && existing.StockTag != stockTag)
                            throw new InvalidOperationException("Cannot change Stock Tag while units are currently reserved.");

                        existing.ItemCode = cleanCode;
                        existing.ItemName = cleanName;
                        existing.Unit = cleanUnit;
                        existing.StockTag = stockTag;
                        existing.IsScarce = isScarce;
                        existing.ReorderPoint = reorderPoint;
                        existing.MaxStockLevel = maxStockLevel;
                    }

                    db.SubmitChanges();
                    scope.Complete();
                }
            }
            catch (ChangeConflictException)
            {
                throw new InvalidOperationException("Another user modified this item at the same time. Please try again.");
            }
        }

        private static void RequireRole(params string[] allowedRoles)
        {
            if (!allowedRoles.Contains(Session.Role))
                throw new UnauthorizedAccessException("Your role (" + Session.Role + ") is not allowed to perform this action.");
        }

        /// <summary>
        /// Returns total unreceived ordered quantity per ItemId across non-cancelled PurchaseOrders.
        /// Connects Inventory visibility to the Purchasing module without duplicating receiving logic.
        /// </summary>
        public Dictionary<int, int> GetIncomingQtyByItem()
        {
            using (var db = new ErpDataContext())
            {
                var openStatuses = new[] { "Draft", "PendingApproval", "Ordered", "PartiallyReceived" };

                return (from l in db.PurchaseOrderLines
                        join o in db.PurchaseOrders on l.PurchaseOrderId equals o.PurchaseOrderId
                        where openStatuses.Contains(o.Status) && l.QtyOrdered > l.QtyReceived
                        group new { l.QtyOrdered, l.QtyReceived } by l.ItemId into g
                        select new
                        {
                            ItemId = g.Key,
                            IncomingQty = g.Sum(x => x.QtyOrdered - x.QtyReceived)
                        })
                        .ToDictionary(x => x.ItemId, x => x.IncomingQty);
            }
        }

        /// <summary>
        /// Returns requisitions that are Approved or PendingFulfillment and have zero remaining shortage (truly ready to issue).
        /// </summary>
        public List<RfListRow> GetReadyToIssueRequisitions()
        {
            using (var db = new ErpDataContext())
            {
                var issuableStatuses = new[] { "Approved", "PendingFulfillment" };

                return db.Requisitions
                    .Where(r => issuableStatuses.Contains(r.Status)
                                && db.RequisitionItems.Any(l => l.RfId == r.RfId)
                                && !db.RequisitionItems.Any(l => l.RfId == r.RfId && l.QtyShortage > 0))
                    .OrderByDescending(r => r.DateCreated)
                    .Select(r => new RfListRow
                    {
                        RfId = r.RfId,
                        RfNumber = r.RfNumber,
                        ProjectName = r.ProjectName,
                        RequestedBy = r.RequestedBy,
                        DateCreated = r.DateCreated,
                        Status = r.Status
                    })
                    .ToList();
            }
        }
        /// <summary>
        /// Returns requisitions that are Approved or PendingFulfillment and have reserved stock ready to issue.
        /// </summary>
        public List<RfListRow> GetIssuableRequisitions()
        {
            using (var db = new ErpDataContext())
            {
                var issuableStatuses = new[] { "Approved", "PendingFulfillment" };

                return db.Requisitions
                    .Where(r => issuableStatuses.Contains(r.Status))
                    .OrderByDescending(r => r.DateCreated)
                    .Select(r => new RfListRow
                    {
                        RfId = r.RfId,
                        RfNumber = r.RfNumber,
                        ProjectName = r.ProjectName,
                        RequestedBy = r.RequestedBy,
                        DateCreated = r.DateCreated,
                        Status = r.Status
                    })
                    .ToList();
            }
        }

        /// <summary>
        /// Prepares an Issuance Slip (IS-YYYY-NNNN) for a requisition that is ready for issuance.
        /// If a slip is already prepared, returns it without creating a duplicate.
        /// </summary>
        public IssuanceSlip PrepareIssuanceSlip(int rfId, string remarks = null)
        {
            RequireRole("Staff", "Owner");

            var options = new TransactionOptions { IsolationLevel = System.Transactions.IsolationLevel.Serializable };
            using (var scope = new TransactionScope(TransactionScopeOption.Required, options))
            using (var db = new ErpDataContext())
            {
                var rf = db.Requisitions.SingleOrDefault(r => r.RfId == rfId);
                if (rf == null) throw new InvalidOperationException("Requisition not found.");
                if (rf.Status != "Approved" && rf.Status != "PendingFulfillment")
                    throw new InvalidOperationException(rf.RfNumber + " is not ready for issuance (" + rf.Status + ").");
                if (db.RequisitionItems.Any(l => l.RfId == rfId && l.QtyShortage > 0))
                    throw new InvalidOperationException(rf.RfNumber + " still has unfulfilled item shortages.");

                var existing = db.IssuanceSlips.FirstOrDefault(s => s.RfId == rfId);
                if (existing != null) return existing;

                var slip = new IssuanceSlip
                {
                    IsNumber = NextIsNumber(db),
                    RfId = rfId,
                    PreparedBy = Session.UserName,
                    DatePrepared = DateTime.Now,
                    Status = "Prepared",
                    Remarks = string.IsNullOrWhiteSpace(remarks) ? null : remarks.Trim()
                };
                db.IssuanceSlips.InsertOnSubmit(slip);
                db.SubmitChanges();
                scope.Complete();
                return slip;
            }
        }

        /// <summary>Legacy overload used by older forms.</summary>
        public void IssueRequisition(int rfId)
        {
            IssueWithSlip(rfId, null, null);
        }

        /// <summary>
        /// Completes issuance against a signed Issuance Slip: deducts QtyReserved from QtyOnHand and QtyReserved,
        /// marks the slip Signed, closes the RF as Fulfilled, and auto-drafts replenishment POs for scarce items
        /// that drop to or below their reorder point.
        /// </summary>
        public IssueResult IssueWithSlip(int rfId, string signedBy, string remarks)
        {
            RequireRole("Staff", "Owner");

            var options = new TransactionOptions { IsolationLevel = System.Transactions.IsolationLevel.Serializable };
            try
            {
                using (var scope = new TransactionScope(TransactionScopeOption.Required, options))
                using (var db = new ErpDataContext())
                {
                    var rf = db.Requisitions.SingleOrDefault(r => r.RfId == rfId);
                    if (rf == null)
                        throw new InvalidOperationException("Requisition not found.");

                    if (rf.Status != "Approved" && rf.Status != "PendingFulfillment")
                        throw new InvalidOperationException(
                            rf.RfNumber + " cannot be issued while status is " + rf.Status + ".");

                    var lines = db.RequisitionItems.Where(l => l.RfId == rfId).ToList();
                    if (lines.Count == 0)
                        throw new InvalidOperationException("Requisition has no items to issue.");

                    if (lines.Any(l => l.QtyShortage > 0))
                        throw new InvalidOperationException(
                            rf.RfNumber + " still has unfulfilled item shortages and cannot be issued yet.");

                    var issuedItems = new List<Item>();
                    foreach (var line in lines)
                    {
                        if (line.QtyReserved <= 0) continue;

                        var item = db.Items.SingleOrDefault(i => i.ItemId == line.ItemId);
                        if (item == null)
                            throw new InvalidOperationException("Referenced inventory item not found.");

                        if (item.QtyOnHand < line.QtyReserved || item.QtyReserved < line.QtyReserved)
                            throw new InvalidOperationException(
                                "Insufficient stock on hand or reserved quantity for " + item.ItemName + ".");

                        item.QtyOnHand -= line.QtyReserved;
                        item.QtyReserved -= line.QtyReserved;
                        line.QtyReserved = 0;
                        issuedItems.Add(item);
                    }

                    var slip = db.IssuanceSlips.FirstOrDefault(s => s.RfId == rfId);
                    if (slip == null)
                    {
                        slip = new IssuanceSlip
                        {
                            IsNumber = NextIsNumber(db),
                            RfId = rfId,
                            PreparedBy = Session.UserName,
                            DatePrepared = DateTime.Now,
                            Status = "Signed"
                        };
                        db.IssuanceSlips.InsertOnSubmit(slip);
                    }
                    slip.Status = "Signed";
                    slip.SignedBy = string.IsNullOrWhiteSpace(signedBy) ? rf.RequestedBy : signedBy.Trim();
                    slip.DateSigned = DateTime.Now;
                    if (!string.IsNullOrWhiteSpace(remarks))
                        slip.Remarks = remarks.Trim().Length <= 255 ? remarks.Trim() : remarks.Trim().Substring(0, 255);

                    rf.Status = RfStatus.Fulfilled.ToString();
                    db.SubmitChanges();

                    // Reorder point check (PDF page 4): raise low-stock alert & draft bulk replenishment PO for scarce items.
                    var result = new IssueResult { IsNumber = slip.IsNumber };
                    var openStatuses = new[] { "Draft", "PendingApproval", "Ordered", "PartiallyReceived" };
                    foreach (var item in issuedItems.Distinct())
                    {
                        int available = Math.Max(0, item.QtyOnHand - item.QtyReserved);
                        if (available > item.ReorderPoint || !item.IsScarce || item.MaxStockLevel <= 0) continue;

                        int incoming = (from pl in db.PurchaseOrderLines
                                        join o in db.PurchaseOrders on pl.PurchaseOrderId equals o.PurchaseOrderId
                                        where pl.ItemId == item.ItemId && openStatuses.Contains(o.Status) && pl.QtyOrdered > pl.QtyReceived
                                        select (int?)(pl.QtyOrdered - pl.QtyReceived)).Sum() ?? 0;

                        int needed = item.MaxStockLevel - available - incoming;
                        if (needed <= 0) continue;

                        bool alreadyOpen = (from pl in db.PurchaseOrderLines
                                            join o in db.PurchaseOrders on pl.PurchaseOrderId equals o.PurchaseOrderId
                                            where pl.ItemId == item.ItemId && openStatuses.Contains(o.Status)
                                            select o.PurchaseOrderId).Any();
                        if (alreadyOpen) continue;

                        var po = PurchasingService.CreateAutoDraftPo(
                            db,
                            null,
                            "PendingApproval",
                            "Low-stock replenishment (" + item.ItemCode + " reached reorder point)",
                            new List<PurchaseLineInput> { new PurchaseLineInput { ItemId = item.ItemId, Qty = needed } });
                        if (po != null) result.ReplenishmentPos.Add(po.PoNumber);
                    }

                    db.SubmitChanges();
                    scope.Complete();
                    return result;
                }
            }
            catch (ChangeConflictException)
            {
                throw new InvalidOperationException(
                    "Another user updated inventory or this requisition at the same time. Please try again.");
            }
        }

        private static string NextIsNumber(ErpDataContext db)
        {
            string prefix = "IS-" + DateTime.Now.Year + "-";
            var last = db.IssuanceSlips.Where(s => s.IsNumber.StartsWith(prefix))
                                       .Select(s => s.IsNumber).OrderByDescending(n => n).FirstOrDefault();
            int seq = last == null ? 0 : int.Parse(last.Substring(prefix.Length));
            return prefix + (seq + 1).ToString("D4");
        }
    }
}