using System;
using System.Collections.Generic;
using System.Linq;
using SolarWorldERP.Data;
using SolarWorldERP.Helpers;

namespace SolarWorldERP.Services
{
    /// <summary>A requisition that currently has some of an item reserved.</summary>
    public class ItemReservation
    {
        public string RfNumber { get; set; }
        public string ProjectName { get; set; }
        public int Qty { get; set; }
        public string Status { get; set; }
    }

    /// <summary>An approved purchase order that still has some of an item to arrive.</summary>
    public class ItemIncoming
    {
        public string PoNumber { get; set; }
        public string SupplierName { get; set; }
        public int Outstanding { get; set; }
        public string Status { get; set; }
    }

    /// <summary>Everything the item document needs: the stock figures, who reserved it and what is on the way.</summary>
    public class ItemDoc
    {
        public int ItemId { get; set; }
        public string ItemCode { get; set; }
        public string ItemName { get; set; }
        public string Unit { get; set; }
        public string StockTag { get; set; }
        public bool IsScarce { get; set; }
        public int QtyOnHand { get; set; }
        public int QtyReserved { get; set; }
        public int ReorderPoint { get; set; }
        public int MaxStockLevel { get; set; }
        public List<ItemReservation> Reservations { get; set; }
        public List<ItemIncoming> Incoming { get; set; }

        public int Available { get { return Math.Max(0, QtyOnHand - QtyReserved); } }
        public int QtyIncoming { get { return Incoming.Sum(i => i.Outstanding); } }
        /// <summary>Same rule as the inventory list: usable stock at or below the reorder point.</summary>
        public bool IsLowStock { get { return (QtyOnHand - QtyReserved) <= ReorderPoint; } }
    }

    /// <summary>Reads one stock item with what is reserved and what is incoming. It only READS data.</summary>
    public class ItemDocumentService
    {
        public ItemDoc GetItemDocument(int itemId)
        {
            if (Session.Role != "Owner" && Session.Role != "Staff")
                throw new UnauthorizedAccessException("Your role is not allowed to perform this action.");

            using (var db = new ErpDataContext())
            {
                var item = db.Items.SingleOrDefault(i => i.ItemId == itemId);
                if (item == null) throw new InvalidOperationException("Item not found.");

                var reservations = (from l in db.RequisitionItems
                                    where l.ItemId == itemId && l.QtyReserved > 0
                                    join r in db.Requisitions on l.RfId equals r.RfId
                                    orderby r.DateCreated descending
                                    select new ItemReservation
                                    {
                                        RfNumber = r.RfNumber,
                                        ProjectName = r.ProjectName,
                                        Qty = l.QtyReserved,
                                        Status = r.Status
                                    }).ToList();

                var openStatuses = new[] { "Ordered", "PartiallyReceived" };
                var incoming = (from l in db.PurchaseOrderLines
                                where l.ItemId == itemId && l.QtyOrdered > l.QtyReceived
                                join o in db.PurchaseOrders on l.PurchaseOrderId equals o.PurchaseOrderId
                                where openStatuses.Contains(o.Status)
                                join s in db.Suppliers on o.SupplierId equals s.SupplierId
                                orderby o.DateCreated descending
                                select new ItemIncoming
                                {
                                    PoNumber = o.PoNumber,
                                    SupplierName = s.SupplierName,
                                    Outstanding = l.QtyOrdered - l.QtyReceived,
                                    Status = o.Status
                                }).ToList();

                return new ItemDoc
                {
                    ItemId = item.ItemId,
                    ItemCode = item.ItemCode,
                    ItemName = item.ItemName,
                    Unit = item.Unit,
                    StockTag = item.StockTag,
                    IsScarce = item.IsScarce,
                    QtyOnHand = item.QtyOnHand,
                    QtyReserved = item.QtyReserved,
                    ReorderPoint = item.ReorderPoint,
                    MaxStockLevel = item.MaxStockLevel,
                    Reservations = reservations,
                    Incoming = incoming
                };
            }
        }
    }
}