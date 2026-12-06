using System;
using System.Collections.Generic;
using System.Linq;
using SolarWorldERP.Data;
using SolarWorldERP.Helpers;

namespace SolarWorldERP.Services
{
    /// <summary>One item line of a purchase order, with what has arrived so far.</summary>
    public class PoLine
    {
        public string ItemCode { get; set; }
        public string ItemName { get; set; }
        public string Unit { get; set; }
        public int Ordered { get; set; }
        public int Received { get; set; }
        public decimal? UnitCost { get; set; }
        public int Outstanding { get { return Ordered - Received; } }
        public decimal? Total { get { return UnitCost.HasValue ? (decimal?)(Ordered * UnitCost.Value) : null; } }
    }

    /// <summary>A pickup task (driver collects from the supplier) that belongs to a purchase order.</summary>
    public class PoDelivery
    {
        public string Number { get; set; }
        public string Status { get; set; }
        public string DrNumber { get; set; }
        public DateTime? ExpectedDate { get; set; }
        public DateTime? PickedUp { get; set; }
        public DateTime? Delivered { get; set; }
        public DateTime? Received { get; set; }
        public string ReportNumber { get; set; }
    }

    /// <summary>Supplier quotation comparison row for a purchase order.</summary>
    public class PoQuotation
    {
        public string SupplierName { get; set; }
        public decimal TotalQuoted { get; set; }
        public bool IsSelected { get; set; }
        public bool IsComplete { get; set; }
    }

    /// <summary>Everything the purchase-order document needs.</summary>
    public class PoDocument
    {
        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; }
        public string Status { get; set; }
        public string PaymentStatus { get; set; }
        public string PaidBy { get; set; }
        public DateTime? DatePaid { get; set; }
        public string SupplierName { get; set; }
        public string SupplierAddress { get; set; }
        public string RfNumber { get; set; }
        public string ProjectName { get; set; }
        public DateTime DateCreated { get; set; }
        public string CreatedBy { get; set; }
        public DateTime? ExpectedDate { get; set; }
        public string Remarks { get; set; }
        public List<PoLine> Lines { get; set; }
        public List<PoDelivery> Deliveries { get; set; }
        public List<PoQuotation> Quotations { get; set; }
        public List<DocEvent> Events { get; set; }

        public int Outstanding { get { return Lines.Sum(l => l.Outstanding); } }
        public bool HasActivePickup { get { return Deliveries.Any(d => d.Status == "Pending" || d.Status == "PickedUp" || d.Status == "Delivered"); } }
        public decimal? OrderTotal
        {
            get
            {
                var costed = Lines.Where(l => l.Total.HasValue).ToList();
                return costed.Count == 0 ? (decimal?)null : costed.Sum(l => l.Total.Value);
            }
        }
    }

    /// <summary>
    /// Reads one purchase order with its lines, pickups and activity, for the Purchasing screen.
    /// It only READS data. The activity list is built from dates and names that are already saved.
    /// </summary>
    public class PurchaseDocumentService
    {
        /// <summary>Works out which purchase order an inbox task belongs to: a PO itself, or a delivery's PO.</summary>
        public int? FindPurchaseOrderId(string kind, int id)
        {
            RequireRole("Owner", "Staff");
            using (var db = new ErpDataContext())
            {
                if (kind == "PO") return id;
                if (kind == "Delivery")
                {
                    var d = db.Deliveries.SingleOrDefault(x => x.DeliveryId == id);
                    return d == null ? (int?)null : d.PurchaseOrderId;
                }
                return null;
            }
        }

        public PoDocument GetPurchaseOrderDocument(int purchaseOrderId)
        {
            RequireRole("Owner", "Staff");
            using (var db = new ErpDataContext())
            {
                var po = db.PurchaseOrders.SingleOrDefault(o => o.PurchaseOrderId == purchaseOrderId);
                if (po == null) throw new InvalidOperationException("Purchase order not found.");

                var supplier = db.Suppliers.SingleOrDefault(s => s.SupplierId == po.SupplierId);
                Requisition rf = po.RfId.HasValue ? db.Requisitions.SingleOrDefault(r => r.RfId == po.RfId.Value) : null;

                var lineRows = db.PurchaseOrderLines.Where(l => l.PurchaseOrderId == purchaseOrderId).ToList();
                var itemLookup = db.Items.ToDictionary(i => i.ItemId);
                var lines = lineRows
                    .Select(l =>
                    {
                        var item = itemLookup[l.ItemId];
                        return new PoLine
                        {
                            ItemCode = item.ItemCode,
                            ItemName = item.ItemName,
                            Unit = item.Unit,
                            Ordered = l.QtyOrdered,
                            Received = l.QtyReceived,
                            UnitCost = l.UnitCost
                        };
                    })
                    .OrderBy(l => l.ItemName)
                    .ToList();

                var itemIds = lineRows.Select(l => l.ItemId).Distinct().ToList();
                var priceRows = itemIds.Count == 0
                    ? new List<SupplierItemPrice>()
                    : db.SupplierItemPrices.Where(p => itemIds.Contains(p.ItemId)).ToList();
                var allSuppliers = db.Suppliers.Where(s => s.IsActive).ToDictionary(s => s.SupplierId, s => s.SupplierName);

                var quotations = priceRows
                    .GroupBy(p => p.SupplierId)
                    .Where(g => allSuppliers.ContainsKey(g.Key) || g.Key == po.SupplierId)
                    .Select(g =>
                    {
                        decimal total = 0m;
                        int matched = 0;
                        foreach (var l in lineRows)
                        {
                            var p = g.FirstOrDefault(x => x.ItemId == l.ItemId);
                            if (p != null) { total += p.UnitCost * l.QtyOrdered; matched++; }
                        }
                        string sName;
                        if (!allSuppliers.TryGetValue(g.Key, out sName)) sName = supplier == null ? "Supplier" : supplier.SupplierName;
                        return new PoQuotation
                        {
                            SupplierName = sName,
                            TotalQuoted = total,
                            IsSelected = g.Key == po.SupplierId,
                            IsComplete = matched == lineRows.Count
                        };
                    })
                    .OrderByDescending(q => q.IsSelected)
                    .ThenBy(q => q.TotalQuoted)
                    .ToList();

                var tasks = db.Deliveries.Where(d => d.PurchaseOrderId == purchaseOrderId).OrderBy(d => d.DeliveryId).ToList();
                var deliveries = tasks.Select(d => new PoDelivery
                {
                    Number = d.DeliveryNumber,
                    Status = d.Status,
                    DrNumber = d.SupplierDrNumber,
                    ExpectedDate = d.ExpectedDate,
                    PickedUp = d.PickedUpDate,
                    Delivered = d.DeliveredDate,
                    Received = d.ReceivedDate,
                    ReportNumber = d.ReportNumber
                }).ToList();

                var events = new List<DocEvent>();
                events.Add(new DocEvent { When = po.DateCreated, Actor = Who(po.CreatedBy), Text = "Created " + po.PoNumber });
                if (po.DateApproved.HasValue)
                    events.Add(new DocEvent
                    {
                        When = po.DateApproved.Value,
                        Actor = Who(po.ApprovedBy),
                        Text = po.Status == "Cancelled" ? "Rejected " + po.PoNumber : "Approved and sent to the supplier"
                    });
                foreach (var d in tasks)
                {
                    if (d.PickedUpDate.HasValue)
                        events.Add(new DocEvent
                        {
                            When = d.PickedUpDate.Value,
                            Actor = Who(d.DriverName),
                            Text = "Picked up goods" + (string.IsNullOrWhiteSpace(d.SupplierDrNumber) ? "" : " (DR " + d.SupplierDrNumber + ")")
                        });
                    if (d.DeliveredDate.HasValue)
                        events.Add(new DocEvent { When = d.DeliveredDate.Value, Actor = Who(d.DriverName), Text = "Delivered to the office" });
                    if (d.ReceivedDate.HasValue)
                        events.Add(new DocEvent { When = d.ReceivedDate.Value, Actor = Who(d.ReceivedBy), Text = "Receiving report " + (d.ReportNumber ?? "") });
                }
                if (po.DatePaid.HasValue)
                    events.Add(new DocEvent { When = po.DatePaid.Value, Actor = Who(po.PaidBy), Text = "Marked supplier payment as paid" });
                if (po.DateClosed.HasValue)
                    events.Add(new DocEvent { When = po.DateClosed.Value, Actor = "System", Text = "Order closed (fully received)" });

                return new PoDocument
                {
                    PurchaseOrderId = po.PurchaseOrderId,
                    PoNumber = po.PoNumber,
                    Status = po.Status,
                    PaymentStatus = po.PaymentStatus,
                    PaidBy = po.PaidBy,
                    DatePaid = po.DatePaid,
                    SupplierName = supplier == null ? "Supplier" : supplier.SupplierName,
                    SupplierAddress = supplier == null ? null : supplier.Address,
                    RfNumber = rf == null ? null : rf.RfNumber,
                    ProjectName = rf == null ? null : rf.ProjectName,
                    DateCreated = po.DateCreated,
                    CreatedBy = po.CreatedBy,
                    ExpectedDate = po.ExpectedDate,
                    Remarks = po.Remarks,
                    Lines = lines,
                    Deliveries = deliveries,
                    Quotations = quotations,
                    Events = events.OrderBy(e => e.When).ToList()
                };
            }
        }

        private static string Who(string name) { return string.IsNullOrWhiteSpace(name) ? "System" : name; }

        private static void RequireRole(params string[] roles)
        {
            if (!roles.Contains(Session.Role)) throw new UnauthorizedAccessException("Your role is not allowed to perform this action.");
        }
    }
}