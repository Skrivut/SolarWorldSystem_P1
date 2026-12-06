-- SolarWorldERP: Presentation demo seed script.
-- Resets transactional tables (IssuanceSlips, DeliveryLines, Deliveries, PurchaseOrderLines, PurchaseOrders,
-- RequisitionItems, Requisitions, SupplierItemPrices, Suppliers) and seeds realistic scenarios for every role.
USE SolarWorldERP;
GO

DELETE FROM dbo.IssuanceSlips;
DELETE FROM dbo.DeliveryLines;
DELETE FROM dbo.Deliveries;
DELETE FROM dbo.PurchaseOrderLines;
DELETE FROM dbo.PurchaseOrders;
DELETE FROM dbo.RequisitionItems;
DELETE FROM dbo.Requisitions;
DELETE FROM dbo.SupplierItemPrices;
DELETE FROM dbo.Suppliers;

DBCC CHECKIDENT ('dbo.IssuanceSlips', RESEED, 0);
DBCC CHECKIDENT ('dbo.DeliveryLines', RESEED, 0);
DBCC CHECKIDENT ('dbo.Deliveries', RESEED, 0);
DBCC CHECKIDENT ('dbo.PurchaseOrderLines', RESEED, 0);
DBCC CHECKIDENT ('dbo.PurchaseOrders', RESEED, 0);
DBCC CHECKIDENT ('dbo.RequisitionItems', RESEED, 0);
DBCC CHECKIDENT ('dbo.Requisitions', RESEED, 0);
DBCC CHECKIDENT ('dbo.SupplierItemPrices', RESEED, 0);
DBCC CHECKIDENT ('dbo.Suppliers', RESEED, 0);
GO

-- Reset stock levels cleanly
UPDATE dbo.Items SET QtyOnHand = 40,  QtyReserved = 0 WHERE ItemCode = 'SP-550';
UPDATE dbo.Items SET QtyOnHand = 6,   QtyReserved = 0 WHERE ItemCode = 'INV-5K';
UPDATE dbo.Items SET QtyOnHand = 200, QtyReserved = 0 WHERE ItemCode = 'MC4-CON';
UPDATE dbo.Items SET QtyOnHand = 500, QtyReserved = 0 WHERE ItemCode = 'PV-CBL-6';
UPDATE dbo.Items SET QtyOnHand = 30,  QtyReserved = 0 WHERE ItemCode = 'MNT-RAIL';
UPDATE dbo.Items SET QtyOnHand = 15,  QtyReserved = 0 WHERE ItemCode = 'BRK-DC';
UPDATE dbo.Items SET QtyOnHand = 10,  QtyReserved = 0 WHERE ItemCode = 'SP-550-S';
GO

-- Realistic Suppliers
INSERT INTO dbo.Suppliers (SupplierName, ContactInfo, Address, IsActive) VALUES
 ('SunPeak Trading Corp.',  '0917-555-0101', '45 Solar Ave, Industrial Park, Cebu City', 1),
 ('SolarGrid Supply Inc.',  '0917-555-0202', '128 North Reclamation Area, Mandaue City', 1),
 ('MetroVolt Distribution', '0917-555-0303', '88 Hernan Cortes St, Mandaue City', 1);

DECLARE @SupA INT = (SELECT SupplierId FROM dbo.Suppliers WHERE SupplierName = 'SunPeak Trading Corp.');
DECLARE @SupB INT = (SELECT SupplierId FROM dbo.Suppliers WHERE SupplierName = 'SolarGrid Supply Inc.');
DECLARE @SupC INT = (SELECT SupplierId FROM dbo.Suppliers WHERE SupplierName = 'MetroVolt Distribution');

DECLARE @SP550  INT = (SELECT ItemId FROM dbo.Items WHERE ItemCode = 'SP-550');
DECLARE @INV5K  INT = (SELECT ItemId FROM dbo.Items WHERE ItemCode = 'INV-5K');
DECLARE @MC4    INT = (SELECT ItemId FROM dbo.Items WHERE ItemCode = 'MC4-CON');
DECLARE @CBL    INT = (SELECT ItemId FROM dbo.Items WHERE ItemCode = 'PV-CBL-6');
DECLARE @RAIL   INT = (SELECT ItemId FROM dbo.Items WHERE ItemCode = 'MNT-RAIL');
DECLARE @BRK    INT = (SELECT ItemId FROM dbo.Items WHERE ItemCode = 'BRK-DC');
DECLARE @SP550S INT = (SELECT ItemId FROM dbo.Items WHERE ItemCode = 'SP-550-S');

-- Supplier quoted prices (for auto-drafting POs & quotation comparison)
INSERT INTO dbo.SupplierItemPrices (SupplierId, ItemId, UnitCost, IsPreferred) VALUES
 (@SupA, @SP550,  10200.00, 0),
 (@SupB, @SP550,   9850.00, 1),
 (@SupC, @SP550,  10050.00, 0),
 (@SupA, @INV5K,  48500.00, 0),
 (@SupB, @INV5K,  46900.00, 1),
 (@SupC, @INV5K,  47500.00, 0),
 (@SupB, @MC4,      180.00, 1),
 (@SupB, @CBL,       95.00, 1),
 (@SupB, @RAIL,    1450.00, 1),
 (@SupB, @BRK,      850.00, 1),
 (@SupB, @SP550S,  9850.00, 1);

-- 1) Submitted RF with shortage + auto-drafted PO (ready for Owner one-click "Approve RF + PO")
-- INV-5K has 6 on hand. RF-2026-0001 requests 8 -> 6 reserved, 2 short; scarce max 15 -> draft PO for 9 units.
INSERT INTO dbo.Requisitions (RfNumber, RequestedBy, ProjectName, StockTag, Status, DateCreated, RequiredDate, CreatedBy)
VALUES ('RF-2026-0001', 'Engr. Marco Reyes', 'Site A - 10kW Commercial Install', 'Project', 'Submitted', DATEADD(HOUR, -3, GETDATE()), DATEADD(DAY, 5, GETDATE()), 'staff1');
DECLARE @Rf1 INT = SCOPE_IDENTITY();
INSERT INTO dbo.RequisitionItems (RfId, ItemId, QtyRequested, QtyReserved, QtyShortage) VALUES
 (@Rf1, @INV5K, 8,  6,  2),
 (@Rf1, @MC4,   40, 40, 0),
 (@Rf1, @RAIL,  10, 10, 0);

INSERT INTO dbo.PurchaseOrders (PoNumber, SupplierId, RfId, Status, PaymentStatus, DateCreated, CreatedBy, ExpectedDate, Remarks)
VALUES ('PO-2026-0001', @SupB, @Rf1, 'Draft', 'NotDue', DATEADD(HOUR, -3, GETDATE()), 'System', DATEADD(DAY, 3, GETDATE()), 'Covers shortage of RF-2026-0001');
DECLARE @Po1 INT = SCOPE_IDENTITY();
INSERT INTO dbo.PurchaseOrderLines (PurchaseOrderId, ItemId, QtyOrdered, QtyReceived, UnitCost) VALUES
 (@Po1, @INV5K, 9, 0, 46900.00);

-- 2) Submitted For-Sale (Retail) RF with full stock available (no PO needed)
INSERT INTO dbo.Requisitions (RfNumber, RequestedBy, ProjectName, StockTag, Status, DateCreated, RequiredDate, CreatedBy)
VALUES ('RF-2026-0002', 'Carla Mendoza', 'Retail Walk-in Order #104', 'ForSale', 'Submitted', DATEADD(HOUR, -5, GETDATE()), DATEADD(DAY, 2, GETDATE()), 'staff1');
DECLARE @Rf2 INT = SCOPE_IDENTITY();
INSERT INTO dbo.RequisitionItems (RfId, ItemId, QtyRequested, QtyReserved, QtyShortage) VALUES
 (@Rf2, @SP550S, 6, 6, 0);

-- 3) PendingFulfillment RF with PartiallyReceived PO (10 accepted, 2 rejected on RR-2026-0001) + follow-up delivery Delivered at office
-- SP-550: 40 on hand; reserve 20 for RF-2026-0003 (14 reserved + 6 short initially? Let's make 15 reserved, 5 short, or 10 accepted + 2 outstanding).
-- Let's make RF-2026-0003 reserve 20 SP-550 + still 5 short (PO-2026-0002 ordered 15: 10 already received & allocated, 5 outstanding on DEL-2026-0002 at office!).
INSERT INTO dbo.Requisitions (RfNumber, RequestedBy, ProjectName, StockTag, Status, DateCreated, RequiredDate, CreatedBy, ApprovedBy, DateApproved)
VALUES ('RF-2026-0003', 'Engr. Marco Reyes', 'Site B - Rooftop Array', 'Project', 'PendingFulfillment', DATEADD(DAY, -2, GETDATE()), DATEADD(DAY, 4, GETDATE()), 'staff1', 'owner1', DATEADD(DAY, -2, GETDATE()));
DECLARE @Rf3 INT = SCOPE_IDENTITY();
INSERT INTO dbo.RequisitionItems (RfId, ItemId, QtyRequested, QtyReserved, QtyShortage) VALUES
 (@Rf3, @SP550, 25, 20, 5),
 (@Rf3, @BRK,   5,  5,  0);

INSERT INTO dbo.PurchaseOrders (PoNumber, SupplierId, RfId, Status, PaymentStatus, DateCreated, CreatedBy, ExpectedDate, ApprovedBy, DateApproved, Remarks)
VALUES ('PO-2026-0002', @SupB, @Rf3, 'PartiallyReceived', 'Unpaid', DATEADD(DAY, -2, GETDATE()), 'System', DATEADD(DAY, 1, GETDATE()), 'owner1', DATEADD(DAY, -2, GETDATE()), 'Covers shortage of RF-2026-0003');
DECLARE @Po2 INT = SCOPE_IDENTITY();
INSERT INTO dbo.PurchaseOrderLines (PurchaseOrderId, ItemId, QtyOrdered, QtyReceived, UnitCost) VALUES
 (@Po2, @SP550, 15, 10, 9850.00);
DECLARE @PoLine2 INT = SCOPE_IDENTITY();

INSERT INTO dbo.Deliveries (DeliveryNumber, PurchaseOrderId, DeliveryAddress, PickupAddress, DriverName, Status, ExpectedDate, PickedUpDate, SupplierDrNumber, DeliveredDate, ReportNumber, ReceivedBy, ReceivedDate, Notes)
VALUES ('DEL-2026-0001', @Po2, 'Office / Warehouse', '128 North Reclamation Area, Mandaue City', 'driver1', 'Received', DATEADD(DAY, -1, GETDATE()), DATEADD(DAY, -1, GETDATE()), 'DR-8841', DATEADD(DAY, -1, GETDATE()), 'RR-2026-0001', 'staff1', DATEADD(HOUR, -18, GETDATE()), '2 panels had cracked glass; supplier sending replacement.');
DECLARE @Del1 INT = SCOPE_IDENTITY();
INSERT INTO dbo.DeliveryLines (DeliveryId, PurchaseOrderLineId, QtyDelivered, QtyAccepted, QtyRejected, RejectReason, DiscrepancyAction) VALUES
 (@Del1, @PoLine2, 12, 10, 2, 'Cracked glass on frame corner', 'Replacement');

-- Follow-up delivery currently at office awaiting Receiving Report (staff1 can click Receive goods!)
INSERT INTO dbo.Deliveries (DeliveryNumber, PurchaseOrderId, DeliveryAddress, PickupAddress, DriverName, Status, ExpectedDate, PickedUpDate, SupplierDrNumber, DeliveredDate, Notes)
VALUES ('DEL-2026-0002', @Po2, 'Office / Warehouse', '128 North Reclamation Area, Mandaue City', 'driver1', 'Delivered', GETDATE(), DATEADD(HOUR, -4, GETDATE()), 'DR-8890', DATEADD(HOUR, -1, GETDATE()), 'Replacement + balance for PO-2026-0002');

-- 4) Pending pickup for Driver (driver1 sees this immediately!)
INSERT INTO dbo.PurchaseOrders (PoNumber, SupplierId, RfId, Status, PaymentStatus, DateCreated, CreatedBy, ExpectedDate, ApprovedBy, DateApproved, Remarks)
VALUES ('PO-2026-0003', @SupA, NULL, 'Ordered', 'Unpaid', DATEADD(HOUR, -10, GETDATE()), 'staff1', DATEADD(DAY, 1, GETDATE()), 'owner1', DATEADD(HOUR, -9, GETDATE()), 'Stock replenishment: DC Breakers');
DECLARE @Po3 INT = SCOPE_IDENTITY();
INSERT INTO dbo.PurchaseOrderLines (PurchaseOrderId, ItemId, QtyOrdered, QtyReceived, UnitCost) VALUES
 (@Po3, @BRK, 20, 0, 820.00);
INSERT INTO dbo.Deliveries (DeliveryNumber, PurchaseOrderId, DeliveryAddress, PickupAddress, Status, ExpectedDate, Notes)
VALUES ('DEL-2026-0003', @Po3, 'Office / Warehouse', '45 Solar Ave, Industrial Park, Cebu City', 'Pending', DATEADD(DAY, 1, GETDATE()), 'Collect 20 DC Breakers');

-- 5) Ready for Issuance RF with Prepared Issuance Slip IS-2026-0001 (ready for requester signature!)
INSERT INTO dbo.Requisitions (RfNumber, RequestedBy, ProjectName, StockTag, Status, DateCreated, RequiredDate, CreatedBy, ApprovedBy, DateApproved)
VALUES ('RF-2026-0004', 'Liza Santos', 'Site D - Residential 5kW', 'Project', 'Approved', DATEADD(HOUR, -8, GETDATE()), DATEADD(DAY, 1, GETDATE()), 'staff1', 'owner1', DATEADD(HOUR, -6, GETDATE()));
DECLARE @Rf4 INT = SCOPE_IDENTITY();
INSERT INTO dbo.RequisitionItems (RfId, ItemId, QtyRequested, QtyReserved, QtyShortage) VALUES
 (@Rf4, @SP550, 12, 12, 0),
 (@Rf4, @MC4,   30, 30, 0),
 (@Rf4, @CBL,  120, 120, 0);
INSERT INTO dbo.IssuanceSlips (IsNumber, RfId, PreparedBy, DatePrepared, Status)
VALUES ('IS-2026-0001', @Rf4, 'staff1', DATEADD(HOUR, -2, GETDATE()), 'Prepared');

-- 6) Returned for revision RF (for staff1 to revise & resubmit)
INSERT INTO dbo.Requisitions (RfNumber, RequestedBy, ProjectName, StockTag, Status, DateCreated, RequiredDate, CreatedBy, ApprovedBy, DateApproved, Remarks)
VALUES ('RF-2026-0005', 'Engr. Marco Reyes', 'Site E - Maintenance', 'Project', 'ReturnedForRevision', DATEADD(HOUR, -12, GETDATE()), DATEADD(DAY, 6, GETDATE()), 'staff1', 'owner1', DATEADD(HOUR, -10, GETDATE()), 'Please verify cable length and reduce mounting rails from 15 to 10.');
DECLARE @Rf5 INT = SCOPE_IDENTITY();
INSERT INTO dbo.RequisitionItems (RfId, ItemId, QtyRequested, QtyReserved, QtyShortage) VALUES
 (@Rf5, @CBL,  100, 0, 100),
 (@Rf5, @RAIL, 15,  0, 15);

-- Sync QtyReserved on Items to exactly match active reservations across Submitted/Approved/PendingFulfillment RFs:
-- SP-550: 20 (RF3) + 12 (RF4) = 32 reserved -> 8 available (<= reorder point 20 -> Low-Stock Alert!)
-- INV-5K: 6 (RF1) = 6 reserved -> 0 available (<= reorder point 3 -> Low-Stock Alert!)
-- MC4-CON: 40 (RF1) + 30 (RF4) = 70 reserved -> 130 available
-- PV-CBL-6: 120 (RF4) = 120 reserved -> 380 available
-- MNT-RAIL: 10 (RF1) = 10 reserved -> 20 available
-- BRK-DC: 5 (RF3) = 5 reserved -> 10 available
-- SP-550-S: 6 (RF2) = 6 reserved -> 4 available (<= reorder point 5 -> Low-Stock Alert!)
UPDATE dbo.Items SET QtyReserved = 32  WHERE ItemId = @SP550;
UPDATE dbo.Items SET QtyReserved = 6   WHERE ItemId = @INV5K;
UPDATE dbo.Items SET QtyReserved = 70  WHERE ItemId = @MC4;
UPDATE dbo.Items SET QtyReserved = 120 WHERE ItemId = @CBL;
UPDATE dbo.Items SET QtyReserved = 10  WHERE ItemId = @RAIL;
UPDATE dbo.Items SET QtyReserved = 5   WHERE ItemId = @BRK;
UPDATE dbo.Items SET QtyReserved = 6   WHERE ItemId = @SP550S;
GO
