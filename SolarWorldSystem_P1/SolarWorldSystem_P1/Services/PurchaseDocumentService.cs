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

    /// <summary>Everything the purchase-order document needs.</summary>
    public class PoDocument
    {
        public int PurchaseOrderId { get; set; }
        public string PoNumber { get; set; }
        public string Status { get; set; }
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

                var lines = (from l in db.PurchaseOrderLines
                             where l.PurchaseOrderId == purchaseOrderId
                             join i in db.Items on l.ItemId equals i.ItemId
                             orderby i.ItemName
                             select new PoLine
                             {
                                 ItemCode = i.ItemCode,
                                 ItemName = i.ItemName,
                                 Unit = i.Unit,
                                 Ordered = l.QtyOrdered,
                                 Received = l.QtyReceived,
                                 UnitCost = l.UnitCost
                             }).ToList();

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
                    events.Add(new DocEvent { When = po.DateApproved.Value, Actor = Who(po.ApprovedBy), Text = "Approved and sent to the supplier" });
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
                if (po.DateClosed.HasValue)
                    events.Add(new DocEvent { When = po.DateClosed.Value, Actor = "System", Text = "Order closed (fully received)" });

                return new PoDocument
                {
                    PurchaseOrderId = po.PurchaseOrderId,
                    PoNumber = po.PoNumber,
                    Status = po.Status,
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