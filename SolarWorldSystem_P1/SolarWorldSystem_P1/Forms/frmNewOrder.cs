using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using SolarWorldERP.Data;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// The "New purchase order" pop-up. It starts with the PURPOSE of the order (stock replenishment, covering a
    /// requisition shortage, or other with a written reason), then the supplier, pickup address, expected date and items.
    /// It calls the same PurchasingService methods as the original form, so no business rule changes.
    /// Built in code (no designer file).
    /// </summary>
    public class frmNewOrder : Form
    {
        private readonly PurchasingService _purchasing = new PurchasingService();
        private readonly ComboBox _purpose = new ComboBox();
        private readonly ComboBox _rf = new ComboBox();
        private readonly Label _rfLabel = new Label();
        private readonly ComboBox _supplier = new ComboBox();
        private readonly TextBox _address = new TextBox();
        private readonly DateTimePicker _expected = new DateTimePicker();
        private readonly Label _remarksLabel = new Label();
        private readonly TextBox _remarks = new TextBox();
        private readonly ComboBox _item = new ComboBox();
        private readonly NumericUpDown _qty = new NumericUpDown();
        private readonly TextBox _cost = new TextBox();
        private readonly DataGridView _grid = new DataGridView();
        private readonly Label _total = new Label();
        private readonly List<Control> _addRow = new List<Control>();

        private List<Supplier> _suppliers = new List<Supplier>();
        private bool _loading;
        private int _lastPurpose;
        // Positions in the Purpose list
        private const int PurposeReplenish = 0, PurposeLowStock = 1, PurposeShortage = 2, PurposeOther = 3;
        private int? _prefillItemId;
        private int _prefillQty = 1;
        private List<ItemChoice> _itemChoices = new List<ItemChoice>();

        /// <summary>The id of the order that was created, or null if the user cancelled.</summary>
        public int? CreatedOrderId { get; private set; }

        /// <summary>Starts the dialog as a stock replenishment with this item and quantity already added. Call before showing it.</summary>
        public void Prefill(int itemId, int qty) { _prefillItemId = itemId; _prefillQty = qty; }

        private class LineTag { public int ItemId; public int Max; }
        private class ItemChoice { public Item Item { get; set; } public string Text { get; set; } }
        private class RfChoice { public RfShortageView Rf { get; set; } public string Text { get; set; } }
        private class LowItem { public int ItemId; public string Text; public int Qty; }

        public frmNewOrder()
        {
            Text = "New purchase order";
            ClientSize = new Size(700, 744);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            BuildLayout();
            Load += (s, e) => LoadData();
        }

        // ----- Layout -----

        private Label Caption(string text, int x, int y, bool bold = false)
        {
            var l = new Label { Text = text, AutoSize = true, Location = new Point(x, y), ForeColor = bold ? Theme.Ink : Theme.Muted, Font = bold ? Theme.Bold : Theme.Small };
            Controls.Add(l);
            return l;
        }

        private void BuildLayout()
        {
            Controls.Add(new Label { Text = "New purchase order", Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(28, 20) });

            Caption("Purpose", 28, 68);
            _purpose.DropDownStyle = ComboBoxStyle.DropDownList;
            _purpose.FlatStyle = FlatStyle.Flat;
            _purpose.Location = new Point(28, 90);
            _purpose.Width = 300;
            _purpose.Items.AddRange(new object[] { "Stock replenishment", "Restock low-stock items", "Cover a requisition shortage", "Other (explain below)" });
            Controls.Add(_purpose);

            _rfLabel.Text = "Requisition with a shortage";
            _rfLabel.AutoSize = true; _rfLabel.Font = Theme.Small; _rfLabel.ForeColor = Theme.Muted;
            _rfLabel.Location = new Point(348, 68);
            Controls.Add(_rfLabel);
            _rf.DropDownStyle = ComboBoxStyle.DropDownList;
            _rf.FlatStyle = FlatStyle.Flat;
            _rf.Location = new Point(348, 90);
            _rf.Width = 324;
            _rf.DisplayMember = "Text";
            Controls.Add(_rf);

            Caption("Supplier", 28, 136);
            _supplier.DropDownStyle = ComboBoxStyle.DropDownList;
            _supplier.FlatStyle = FlatStyle.Flat;
            _supplier.Location = new Point(28, 158);
            _supplier.Width = 300;
            _supplier.DisplayMember = "SupplierName";
            Controls.Add(_supplier);
            var newSupplier = new Button { Text = "+ New supplier", Size = new Size(130, 28), Location = new Point(338, 156) };
            Theme.StyleGhostButton(newSupplier);
            newSupplier.Click += (s, e) => NewSupplier();
            Controls.Add(newSupplier);

            Caption("Pickup address (where the driver collects the goods)", 28, 204);
            _address.BorderStyle = BorderStyle.FixedSingle;
            _address.Location = new Point(28, 226);
            _address.Width = 644;
            Controls.Add(_address);

            Caption("Expected date (optional)", 28, 272);
            _expected.Format = DateTimePickerFormat.Short;
            _expected.ShowCheckBox = true;
            _expected.Checked = false;
            _expected.Location = new Point(28, 294);
            _expected.Width = 200;
            Controls.Add(_expected);

            _remarksLabel.AutoSize = true; _remarksLabel.Font = Theme.Small; _remarksLabel.ForeColor = Theme.Muted;
            _remarksLabel.Location = new Point(252, 272);
            Controls.Add(_remarksLabel);
            _remarks.BorderStyle = BorderStyle.FixedSingle;
            _remarks.Location = new Point(252, 294);
            _remarks.Width = 420;
            Controls.Add(_remarks);

            Caption("Items", 28, 340, true);
            _addRow.Add(Caption("Qty", 338, 346));
            _addRow.Add(Caption("Unit cost (PHP)", 418, 346));
            _item.DropDownStyle = ComboBoxStyle.DropDownList;
            _item.FlatStyle = FlatStyle.Flat;
            _item.Location = new Point(28, 364);
            _item.Width = 300;
            _item.DisplayMember = "Text";
            Controls.Add(_item);
            _addRow.Add(_item);
            _qty.Minimum = 1; _qty.Maximum = 100000; _qty.Value = 1;
            _qty.Location = new Point(338, 364); _qty.Width = 70;
            Controls.Add(_qty);
            _addRow.Add(_qty);
            _cost.BorderStyle = BorderStyle.FixedSingle;
            _cost.Location = new Point(418, 364); _cost.Width = 150;
            Controls.Add(_cost);
            _addRow.Add(_cost);
            var add = new Button { Text = "Add item", Size = new Size(90, 28), Location = new Point(582, 362) };
            Theme.StyleGhostButton(add);
            add.Click += (s, e) => AddItem();
            Controls.Add(add);
            _addRow.Add(add);

            _grid.Location = new Point(28, 400);
            _grid.Size = new Size(644, 230);
            Theme.StyleGrid(_grid);
            _grid.ReadOnly = false;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            _grid.Columns.Add("item", "ITEM");
            _grid.Columns.Add("qty", "QTY");
            _grid.Columns.Add("cost", "UNIT COST");
            _grid.Columns.Add("total", "TOTAL");
            _grid.Columns[0].ReadOnly = true;
            _grid.Columns[3].ReadOnly = true;
            _grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            for (int i = 1; i <= 3; i++)
            {
                _grid.Columns[i].Width = 110;
                _grid.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            _grid.CellEndEdit += (s, e) => { RecalcRow(_grid.Rows[e.RowIndex]); RecalcTotal(); };
            _grid.DataError += (s, e) => e.ThrowException = false;
            Controls.Add(_grid);

            var remove = new Button { Text = "Remove selected", Size = new Size(150, 28), Location = new Point(28, 638) };
            Theme.StyleGhostButton(remove);
            remove.Click += (s, e) => RemoveSelected();
            Controls.Add(remove);

            _total.AutoSize = false;
            _total.TextAlign = ContentAlignment.MiddleRight;
            _total.Font = Theme.Bold;
            _total.ForeColor = Theme.Ink;
            _total.Location = new Point(330, 638);
            _total.Size = new Size(342, 28);
            Controls.Add(_total);

            var cancel = new Button { Text = "Cancel", Size = new Size(100, 34), Location = new Point(28, 696), DialogResult = DialogResult.Cancel };
            var draft = new Button { Text = "Save as draft", Size = new Size(130, 34), Location = new Point(370, 696) };
            var submit = new Button { Text = "Save and submit", Size = new Size(162, 34), Location = new Point(510, 696) };
            Theme.StyleGhostButton(cancel);
            Theme.StyleGhostButton(draft);
            Theme.StylePrimaryButton(submit);
            draft.Click += (s, e) => Save(false);
            submit.Click += (s, e) => Save(true);
            CancelButton = cancel;
            Controls.Add(cancel);
            Controls.Add(draft);
            Controls.Add(submit);
        }

        // ----- Loading -----

        private void LoadData()
        {
            _loading = true;
            try
            {
                LoadSuppliers(null);
                var items = _purchasing.GetItems().OrderBy(i => i.ItemName)
                            .Select(i => new ItemChoice { Item = i, Text = i.ItemCode + " - " + i.ItemName }).ToList();
                _item.DataSource = items;
                _itemChoices = items;
                var rfs = _purchasing.GetRequisitionsWithShortage()
                          .Select(r => new RfChoice { Rf = r, Text = r.RfNumber + " \u00b7 " + r.ProjectName + " (" + r.TotalShort + " short)" }).ToList();
                _rf.DataSource = rfs;
                _rf.SelectedIndex = -1;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not load the lists.\r\n" + ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            _purpose.SelectedIndex = 0;
            _loading = false;

            _purpose.SelectedIndexChanged += (s, e) => OnPurposeChanged();
            _rf.SelectedIndexChanged += (s, e) => OnRfChanged();
            _supplier.SelectedIndexChanged += (s, e) => OnSupplierChanged();
            _item.SelectedIndexChanged += (s, e) => SuggestCost();
            ApplyPurpose();
            OnSupplierChanged();
            RecalcTotal();

            if (_prefillItemId.HasValue)
            {
                // Auto-pick a supplier with a quoted price for this item if available.
                var prices = _purchasing.GetSupplierPrices().Where(p => p.ItemId == _prefillItemId.Value).ToList();
                var preferred = prices.OrderByDescending(p => p.IsPreferred).ThenBy(p => p.UnitCost).FirstOrDefault();
                if (preferred != null)
                {
                    int supIdx = _suppliers.FindIndex(s => s.SupplierId == preferred.SupplierId);
                    if (supIdx >= 0) _supplier.SelectedIndex = supIdx;
                }

                int index = _itemChoices.FindIndex(c => c.Item.ItemId == _prefillItemId.Value);
                if (index >= 0)
                {
                    _item.SelectedIndex = index;
                    int qty = Math.Max(1, _prefillQty);
                    decimal? cost = preferred != null ? (decimal?)preferred.UnitCost : null;
                    AddRow(_itemChoices[index].Item.ItemId, _itemChoices[index].Text, qty, cost, 0);
                    RecalcTotal();
                }
            }
        }

        private void LoadSuppliers(int? selectId)
        {
            _suppliers = _purchasing.GetSuppliers(true).OrderBy(s => s.SupplierName).ToList();
            _supplier.DataSource = null;
            _supplier.DataSource = _suppliers;
            _supplier.SelectedIndex = -1;
            if (selectId.HasValue)
                _supplier.SelectedIndex = _suppliers.FindIndex(s => s.SupplierId == selectId.Value);
        }

        // ----- Purpose, supplier -----

        private void OnPurposeChanged()
        {
            if (_loading) return;
            int p = _purpose.SelectedIndex;

            if (p == PurposeShortage && _rf.Items.Count == 0)
            {
                MessageBox.Show(this, "No approved requisition has a shortage right now.", "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _purpose.SelectedIndex = _lastPurpose;
                return;
            }

            // Restock low-stock items: find the scarce items that need ordering before changing anything.
            List<LowItem> low = null;
            if (p == PurposeLowStock)
            {
                try { low = FindLowStock(); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    _purpose.SelectedIndex = _lastPurpose;
                    return;
                }
                if (low.Count == 0)
                {
                    MessageBox.Show(this, "No scarce item is low on stock right now, or the stock that is already on order covers it.",
                                    "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    _purpose.SelectedIndex = _lastPurpose;
                    return;
                }
            }

            // Shortage and low-stock orders fill in their own lines, so switching to or from them starts the list again.
            bool reset = p == PurposeShortage || _lastPurpose == PurposeShortage || p == PurposeLowStock || _lastPurpose == PurposeLowStock;
            if (reset && _grid.Rows.Count > 0) _grid.Rows.Clear();
            if (low != null)
            {
                var sup = _supplier.SelectedItem as Supplier;
                foreach (var l in low)
                {
                    decimal? suggested = sup == null ? null : _purchasing.GetSuggestedUnitCost(sup.SupplierId, l.ItemId);
                    AddRow(l.ItemId, l.Text, l.Qty, suggested, 0);
                }
            }
            RecalcTotal();

            _lastPurpose = p;
            ApplyPurpose();
        }

        // Scarce items at or below their reorder point, with the quantity that fills them up to their maximum level
        // (the stock that is already on its way is taken into account).
        private List<LowItem> FindLowStock()
        {
            var inventory = new InventoryService();
            var incoming = inventory.GetIncomingQtyByItem();
            var result = new List<LowItem>();
            foreach (var r in inventory.GetItems(null, null, true).Where(x => x.IsScarce).OrderBy(x => x.ItemName))
            {
                int onTheWay;
                incoming.TryGetValue(r.ItemId, out onTheWay);
                int need = ReplenishHelper.Needed(r, onTheWay);
                if (need <= 0) continue;
                result.Add(new LowItem { ItemId = r.ItemId, Text = r.ItemCode + " - " + r.ItemName, Qty = need });
            }
            var blocked = new HashSet<int>(new OrderCheckService().FindOpenOrders(result.Select(x => x.ItemId)).Select(h => h.ItemId));
            result.RemoveAll(x => blocked.Contains(x.ItemId));
            return result;
        }

        private void ApplyPurpose()
        {
            int p = _purpose.SelectedIndex;
            bool shortage = p == PurposeShortage;
            _rfLabel.Visible = shortage;
            _rf.Visible = shortage;
            foreach (var c in _addRow) c.Visible = !shortage;
            _remarksLabel.Text = p == PurposeOther ? "Reason (required)" : "Remarks (optional)";
            if (shortage) _rf.SelectedIndex = -1;
        }

        private void OnRfChanged()
        {
            if (_loading) return;
            var choice = _rf.SelectedItem as RfChoice;
            if (choice == null) return;
            try
            {
                _grid.Rows.Clear();
                var sup = _supplier.SelectedItem as Supplier;
                var itemsById = _itemChoices.ToDictionary(c => c.Item.ItemId, c => c.Item);
                foreach (var line in _purchasing.GetShortageLines(choice.Rf.RfId))
                {
                    Item item;
                    int qty = line.QtyShort;
                    int max = line.QtyShort;
                    if (itemsById.TryGetValue(line.ItemId, out item) && item.IsScarce && item.MaxStockLevel > 0)
                    {
                        qty = Math.Max(line.QtyShort, item.MaxStockLevel - item.QtyOnHand);
                        max = Math.Max(line.QtyShort, item.MaxStockLevel);
                    }
                    decimal? suggested = sup == null ? null : _purchasing.GetSuggestedUnitCost(sup.SupplierId, line.ItemId);
                    AddRow(line.ItemId, line.ItemCode + " - " + line.ItemName, qty, suggested, max);
                }
                RecalcTotal();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void OnSupplierChanged()
        {
            if (_loading) return;
            var supplier = _supplier.SelectedItem as Supplier;
            _address.Text = supplier == null ? "" : (supplier.Address ?? "");
            SuggestCost();
            // Fill any blank unit-cost cells in the grid from this supplier's price list.
            if (supplier != null)
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    var tag = (LineTag)row.Tag;
                    decimal? existing;
                    if (TryCost(Convert.ToString(row.Cells[2].Value), out existing) && existing.HasValue) continue;
                    var suggested = _purchasing.GetSuggestedUnitCost(supplier.SupplierId, tag.ItemId);
                    if (suggested.HasValue)
                    {
                        row.Cells[2].Value = suggested.Value.ToString("0.00");
                        RecalcRow(row);
                    }
                }
                RecalcTotal();
            }
        }

        private void SuggestCost()
        {
            if (_loading) return;
            var supplier = _supplier.SelectedItem as Supplier;
            var choice = _item.SelectedItem as ItemChoice;
            if (supplier == null || choice == null) return;
            var suggested = _purchasing.GetSuggestedUnitCost(supplier.SupplierId, choice.Item.ItemId);
            if (suggested.HasValue) _cost.Text = suggested.Value.ToString("0.00");
        }

        private void NewSupplier()
        {
            string name = ReasonDialog.Ask(this, "New supplier", "Supplier name:");
            if (name == null) return;
            try
            {
                var created = _purchasing.AddSupplier(name, null, null);
                _loading = true;
                LoadSuppliers(created.SupplierId);
                _loading = false;
                OnSupplierChanged();   // clears the address so you can type the new supplier's
                _address.Focus();
            }
            catch (Exception ex)
            {
                _loading = false;
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ----- Item lines -----

        private void AddItem()
        {
            var choice = _item.SelectedItem as ItemChoice;
            if (choice == null) { Warn("Choose an item."); return; }
            decimal? cost;
            if (!TryCost(_cost.Text, out cost)) { Warn("The unit cost must be a number that is not negative."); return; }
            if (!cost.HasValue || cost.Value <= 0) { Warn("Enter the unit cost. Every item needs a price above zero."); return; }
            int qty = (int)_qty.Value;

            foreach (DataGridViewRow row in _grid.Rows)
            {
                var tag = (LineTag)row.Tag;
                if (tag.ItemId != choice.Item.ItemId) continue;
                int existing;
                int.TryParse(Convert.ToString(row.Cells[1].Value), out existing);
                row.Cells[1].Value = existing + qty;
                if (cost.HasValue) row.Cells[2].Value = cost.Value.ToString("0.00");
                RecalcRow(row);
                RecalcTotal();
                return;
            }
            AddRow(choice.Item.ItemId, choice.Text, qty, cost, 0);
            RecalcTotal();
            _cost.Clear();
            _qty.Value = 1;
        }

        private void AddRow(int itemId, string text, int qty, decimal? cost, int max)
        {
            int i = _grid.Rows.Add(text, qty, cost.HasValue ? cost.Value.ToString("0.00") : "", "-");
            _grid.Rows[i].Tag = new LineTag { ItemId = itemId, Max = max };
            RecalcRow(_grid.Rows[i]);
        }

        private void RemoveSelected()
        {
            foreach (DataGridViewRow row in _grid.SelectedRows.Cast<DataGridViewRow>().ToList())
                _grid.Rows.Remove(row);
            RecalcTotal();
        }

        private void RecalcRow(DataGridViewRow row)
        {
            int q;
            decimal? c;
            bool okQty = int.TryParse(Convert.ToString(row.Cells[1].Value), out q);
            bool okCost = TryCost(Convert.ToString(row.Cells[2].Value), out c);
            row.Cells[3].Value = okQty && okCost && c.HasValue ? (q * c.Value).ToString("N2") : "-";
        }

        private void RecalcTotal()
        {
            decimal sum = 0;
            foreach (DataGridViewRow row in _grid.Rows)
            {
                decimal t;
                if (decimal.TryParse(Convert.ToString(row.Cells[3].Value), NumberStyles.Number, CultureInfo.CurrentCulture, out t)) sum += t;
            }
            _total.Text = "Order total:  PHP " + sum.ToString("N2");
        }

        private static bool TryCost(string text, out decimal? cost)
        {
            cost = null;
            if (string.IsNullOrWhiteSpace(text)) return true;
            decimal d;
            if (!decimal.TryParse(text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out d) || d < 0) return false;
            cost = d;
            return true;
        }

        // ----- Saving -----

        private void Save(bool submit)
        {
            _grid.EndEdit();
            var supplier = _supplier.SelectedItem as Supplier;
            if (supplier == null) { Warn("Choose a supplier."); return; }

            int p = _purpose.SelectedIndex;
            int? rfId = null;
            string rfNumber = null;
            if (p == PurposeShortage)
            {
                var rc = _rf.SelectedItem as RfChoice;
                if (rc == null) { Warn("Choose the requisition this order covers."); return; }
                rfId = rc.Rf.RfId;
                rfNumber = rc.Rf.RfNumber;
            }

            string reason = _remarks.Text.Trim();
            if (p == PurposeOther && reason.Length == 0) { Warn("Please write why this order is needed."); return; }

            var lines = new List<PurchaseLineInput>();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                var tag = (LineTag)row.Tag;
                string name = Convert.ToString(row.Cells[0].Value);
                int q;
                if (!int.TryParse(Convert.ToString(row.Cells[1].Value), out q) || q <= 0) { Warn("Check the quantity of " + name + "."); return; }
                if (tag.Max > 0 && q > tag.Max) { Warn(name + " cannot exceed " + tag.Max + " units."); return; }
                decimal? c;
                if (!TryCost(Convert.ToString(row.Cells[2].Value), out c)) { Warn("Check the unit cost of " + name + "."); return; }
                if (!c.HasValue || c.Value <= 0) { Warn("Enter the unit cost of " + name + ". Every item needs a price above zero."); return; }
                lines.Add(new PurchaseLineInput { ItemId = tag.ItemId, Qty = q, UnitCost = c });
            }
            if (lines.Count == 0) { Warn("Add at least one item."); return; }

            // An item that is already on an open order is not ordered again (orders for a requisition shortage are checked by the service).
            if (p != PurposeShortage)
            {
                List<OpenOrderHit> hits;
                try { hits = new OrderCheckService().FindOpenOrders(lines.Select(l => l.ItemId)); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                if (hits.Count > 0)
                {
                    var sb = new StringBuilder("This order was not saved, because these items are already on an open order:\r\n\r\n");
                    foreach (var h in hits)
                        sb.AppendLine(h.ItemName + " is on " + h.PoNumber + " (" + h.StatusText + ", " + h.Outstanding + " outstanding).");
                    sb.AppendLine();
                    sb.Append("Finish or cancel that order first, or remove the item from this one.");
                    Warn(sb.ToString());
                    return;
                }
            }

            string address = _address.Text.Trim();
            if (submit && address.Length == 0) { Warn("Type the supplier's pickup address, so the driver knows where to collect the goods."); return; }

            try
            {
                if (address.Length > 0 && address != (supplier.Address ?? ""))
                {
                    _purchasing.SetSupplierAddress(supplier.SupplierId, address);
                    supplier.Address = address;
                }
                // The purpose is saved with the order, so anyone can see why it was made.
                string remarks = p == PurposeReplenish ? "Stock replenishment" : p == PurposeLowStock ? "Restock of low-stock items" : p == PurposeShortage ? "Covers the shortage of " + rfNumber : "Other";
                if (reason.Length > 0) remarks += ": " + reason;
                DateTime? expected = _expected.Checked ? (DateTime?)_expected.Value.Date : null;

                var order = _purchasing.CreateOrder(supplier.SupplierId, rfId, expected, remarks, lines);
                CreatedOrderId = order.PurchaseOrderId;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            if (submit)
            {
                try { _purchasing.SubmitForApproval(CreatedOrderId.Value); }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "The order was saved as a draft, but it could not be submitted:\r\n" + ex.Message,
                                    "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            DialogResult = DialogResult.OK;
        }

        private void Warn(string text)
        {
            MessageBox.Show(this, text, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}