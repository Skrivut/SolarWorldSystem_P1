using System;
using System.Collections.Generic;
using System.Linq;
using SolarWorldERP.Data;
using SolarWorldERP.Helpers;

namespace SolarWorldERP.Services
{
    /// <summary>An item that is already waiting on an open purchase order.</summary>
    public class OpenOrderHit
    {
        public int ItemId { get; set; }
        public string ItemName { get; set; }
        public string PoNumber { get; set; }
        public string Status { get; set; }
        public int Outstanding { get; set; }

        /// <summary>The status in plain words, for messages.</summary>
        public string StatusText
        {
            get
            {
                switch (Status)
                {
                    case "Draft": return "draft";
                    case "PendingApproval": return "awaiting approval";
                    case "Ordered": return "ordered";
                    case "PartiallyReceived": return "partly received";
                    default: return Status;
                }
            }
        }
    }

    /// <summary>
    /// Checks whether items are already on an open purchase order, so the same item is not ordered twice by mistake.
    /// An order is open while it is a draft, awaiting approval, ordered or partly received, and still has something to arrive.
    /// It only READS data.
    /// </summary>
    public class OrderCheckService
    {
        public List<OpenOrderHit> FindOpenOrders(IEnumerable<int> itemIds)
        {
            if (Session.Role != "Owner" && Session.Role != "Staff")
                throw new UnauthorizedAccessException("Your role is not allowed to perform this action.");

            var ids = itemIds.Distinct().ToList();
            if (ids.Count == 0) return new List<OpenOrderHit>();
            var openStatuses = new[] { "Draft", "PendingApproval", "Ordered", "PartiallyReceived" };

            using (var db = new ErpDataContext())
            {
                return (from l in db.PurchaseOrderLines
                        where ids.Contains(l.ItemId) && l.QtyOrdered > l.QtyReceived
                        join o in db.PurchaseOrders on l.PurchaseOrderId equals o.PurchaseOrderId
                        where openStatuses.Contains(o.Status)
                        join i in db.Items on l.ItemId equals i.ItemId
                        orderby i.ItemName, o.PoNumber
                        select new OpenOrderHit
                        {
                            ItemId = i.ItemId,
                            ItemName = i.ItemName,
                            PoNumber = o.PoNumber,
                            Status = o.Status,
                            Outstanding = l.QtyOrdered - l.QtyReceived
                        }).ToList();
            }
        }
    }
}