using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// The Inventory module: every stock item in a list on the left (low-stock items first, then project stock and
    /// for-sale stock), and the selected item as a document on the right with its stock figures, what is reserved
    /// and what is incoming. Built in code (no designer file).
    /// </summary>
    public class frmStock : Form
    {
        private static readonly string[] BucketNames = { "Low stock", "Project stock", "For sale" };

        private readonly InventoryService _inventory = new InventoryService();
        private readonly ItemDocumentService _documents = new ItemDocumentService();
        private readonly FlowLayoutPanel _list = new FlowLayoutPanel();
        private readonly ItemDocumentView _detail = new ItemDocumentView();
        private readonly ActionBar _actions = new ActionBar();
        private readonly Label _count = new Label();
        private readonly ComboBox _filter = new ComboBox();
        private readonly TextBox _search = new TextBox();
        private readonly ToolTip _tip = new ToolTip();
        private List<InventoryItemRow> _all = new List<InventoryItemRow>();
        private int? _selectedId;
        private string _selectCode;   // after adding an item, select it by its code
        private string _notice;

        public frmStock()
        {
            Text = "Inventory";
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            BuildLayout();
            Load += (s, e) => Reload();
        }

        // ----- Layout -----

        private void BuildLayout()
        {
            var left = new Panel { Dock = DockStyle.Left, Width = 400, BackColor = Theme.LeftPane };
            var line = new Panel { Dock = DockStyle.Left, Width = 1, BackColor = Theme.Hairline };

            _detail.Dock = DockStyle.Fill;
            _detail.BackColor = Theme.Canvas;
            _actions.Dock = DockStyle.Top;
            _actions.ActionCompleted += (s, e) => OnActionCompleted();
            var right = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas };
            right.Controls.Add(_detail);
            right.Controls.Add(_actions);

            Controls.Add(right);
            Controls.Add(line);
            Controls.Add(left);

            _list.Dock = DockStyle.Fill;
            _list.FlowDirection = FlowDirection.TopDown;
            _list.WrapContents = false;
            _list.AutoScroll = true;
            _list.BackColor = Theme.LeftPane;
            _list.Padding = new Padding(0);
            _list.Resize += (s, e) => ResizeRows();

            var header = new Panel { Dock = DockStyle.Top, Size = new Size(400, 132), BackColor = Theme.LeftPane };
            header.Controls.Add(new Label { Text = "Inventory", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(24, 16) });

            _count.Font = Theme.Small;
            _count.ForeColor = Theme.Muted;
            _count.AutoSize = true;
            _count.Location = new Point(24, 56);
            header.Controls.Add(_count);

            var refresh = new Label { Text = "Refresh", Font = Theme.Small, ForeColor = Theme.Navy, AutoSize = true, Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(400 - 24 - 44, 56) };
            refresh.Click += (s, e) => Reload();
            header.Controls.Add(refresh);

            if (Permissions.CanEditItems)
            {
                var btn = new Button { Text = "+ New item", Size = new Size(110, 30), Location = new Point(400 - 24 - 110, 14), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                Theme.StylePrimaryButton(btn);
                btn.Click += (s, e) => NewItem();
                header.Controls.Add(btn);
            }

            _filter.DropDownStyle = ComboBoxStyle.DropDownList;
            _filter.FlatStyle = FlatStyle.Flat;
            _filter.Location = new Point(24, 90);
            _filter.Width = 150;
            _filter.Items.AddRange(new object[] { "All items", "Low stock", "Project", "For sale" });
            _filter.SelectedIndex = 0;
            _filter.SelectedIndexChanged += (s, e) => ApplyFilter();
            header.Controls.Add(_filter);

            _search.BorderStyle = BorderStyle.FixedSingle;
            _search.Location = new Point(186, 90);
            _search.Width = 190;
            _search.TextChanged += (s, e) => ApplyFilter();
            _tip.SetToolTip(_search, "Search by item code or name");
            header.Controls.Add(_search);

            left.Controls.Add(_list);
            left.Controls.Add(header);
        }

        // ----- Loading and showing the list -----

        private void Reload()
        {
            try { _all = _inventory.GetItems(null, null, false); }
            catch (Exception ex)
            {
                _all = new List<InventoryItemRow>();
                _detail.ShowMessage("Could not load the stock list.\r\n" + ex.Message);
            }

            if (_selectCode != null)
            {
                var added = _all.FirstOrDefault(r => string.Equals(r.ItemCode, _selectCode, StringComparison.OrdinalIgnoreCase));
                if (added != null) _selectedId = added.ItemId;
                _selectCode = null;
            }
            ApplyFilter();

            if (_selectedId.HasValue && _all.Any(r => r.ItemId == _selectedId.Value)) ShowDetail(_selectedId.Value);
            else
            {
                _selectedId = null;
                _detail.ShowMessage("Select an item from the list.");
                _actions.Set("", new List<ActionDef>());
            }
        }

        private void ApplyFilter()
        {
            string q = _search.Text.Trim().ToLower();
            int f = _filter.SelectedIndex;   // 0 all, 1 low stock, 2 project, 3 for sale

            var rows = _all.Where(r => (f == 0 ||
                                        (f == 1 && r.IsLowStock) ||
                                        (f == 2 && r.StockTag == "Project") ||
                                        (f == 3 && r.StockTag == "ForSale")) &&
                                       (q.Length == 0 || (r.ItemCode + " " + r.ItemName).ToLower().Contains(q)))
                           .ToList();
            _count.Text = rows.Count + " items";

            _list.SuspendLayout();
            foreach (Control c in _list.Controls.Cast<Control>().ToList()) c.Dispose();

            for (int b = 0; b < BucketNames.Length; b++)
            {
                var group = rows.Where(r => Bucket(r) == b).OrderBy(r => r.ItemName).ToList();
                if (group.Count == 0) continue;

                _list.Controls.Add(new GroupHeader(BucketNames[b], group.Count));
                foreach (var r in group)
                {
                    var item = new InboxItem
                    {
                        Group = r.IsLowStock ? InboxGroup.OwnerApprovals : InboxGroup.PendingDeliveries,   // amber dot for low stock, hollow otherwise
                        Kind = "Item",
                        Id = r.ItemId,
                        Title = r.ItemName,
                        Subtitle = r.ItemCode + " \u00b7 on hand " + r.QtyOnHand + (r.IsScarce ? " \u00b7 scarce" : ""),
                        RightText = r.QtyAvailable + " free",
                        Status = r.IsScarce ? "Scarce" : "Normal"
                    };
                    var row = new InboxRow(item);
                    row.RowClicked += OnRowClicked;
                    if (_selectedId == r.ItemId) row.IsSelected = true;
                    _list.Controls.Add(row);
                }
            }

            if (rows.Count == 0)
                _list.Controls.Add(new Label { Text = "No items match.", ForeColor = Theme.Muted, Font = Theme.Body, Height = 60, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0) });

            ResizeRows();
            _list.ResumeLayout();
        }

        private void ResizeRows()
        {
            int w = _list.ClientSize.Width - _list.Padding.Horizontal;
            foreach (Control c in _list.Controls) c.Width = w;
        }

        private void OnRowClicked(object sender, EventArgs e)
        {
            var clicked = (InboxRow)sender;
            foreach (Control c in _list.Controls)
            {
                var row = c as InboxRow;
                if (row != null) row.IsSelected = (row == clicked);
            }
            _selectedId = clicked.Item.Id;
            ShowDetail(clicked.Item.Id);
        }

        private void ShowDetail(int itemId)
        {
            try
            {
                var doc = _documents.GetItemDocument(itemId);
                _detail.ShowDocument(doc);
                _actions.Set("Inventory / " + doc.ItemCode, BuildActions(doc));
            }
            catch (Exception ex)
            {
                _detail.ShowMessage("Could not open this item.\r\n" + ex.Message);
                _actions.Set("", new List<ActionDef>());
            }
        }

        // ----- Action buttons for the selected item -----

        private List<ActionDef> BuildActions(ItemDoc doc)
        {
            var list = new List<ActionDef>();
            int id = doc.ItemId;

            if (Permissions.CanEditItems)
                list.Add(new ActionDef { Text = "Edit item", Style = "ghost", Run = () => EditItem(id) });

            // Only scarce items are restocked in bulk, so only they get the button (other items are ordered per project).
            if (doc.IsLowStock && doc.IsScarce && Permissions.CanPreparePurchaseOrders)
                list.Add(new ActionDef
                {
                    Text = "Prepare order",
                    Style = "primary",
                    Run = () =>
                    {
                        if (ReplenishHelper.Open(this, id) == null) return false;
                        _notice = "Draft order created. Find it in Purchasing.";
                        return true;
                    }
                });
            return list;
        }

        private bool EditItem(int itemId)
        {
            using (var form = new frmItemEdit(itemId))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return false;
                _notice = form.SavedCode + " saved.";
                return true;
            }
        }

        private void NewItem()
        {
            using (var form = new frmItemEdit(0))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return;
                _selectCode = form.SavedCode;
                _notice = form.SavedCode + " added.";
            }
            OnActionCompleted();
        }

        private void OnActionCompleted()
        {
            Reload();
            if (_notice != null) { _actions.Notice(_notice); _notice = null; }
        }

        // Low-stock items are listed first; the rest are grouped by tag.
        private static int Bucket(InventoryItemRow r)
        {
            if (r.IsLowStock) return 0;
            return r.StockTag == "ForSale" ? 2 : 1;
        }
    }

    /// <summary>
    /// Restocking helper shared by the Inventory screen and the Inbox: opens the new-order dialog with the item
    /// already added and a suggested quantity. Scarce items are filled up to their maximum level; the quantity already
    /// on its way is taken into account.
    /// </summary>
    internal static class ReplenishHelper
    {
        /// <summary>
        /// How much to order for an item: scarce items fill up to their maximum level, other items to twice the reorder point,
        /// minus the free stock and the stock already on its way. Zero or less means nothing needs ordering.
        /// </summary>
        public static int Needed(InventoryItemRow row, int incoming)
        {
            int target = (row.IsScarce && row.MaxStockLevel > 0) ? row.MaxStockLevel : row.ReorderPoint * 2;
            return target - row.QtyAvailable - incoming;
        }

        /// <summary>Returns the id of the draft order that was created, or null if the dialog was cancelled.</summary>
        public static int? Open(IWin32Window owner, int itemId)
        {
            var inventory = new InventoryService();
            var row = inventory.GetItems(null, null, false).FirstOrDefault(r => r.ItemId == itemId);
            if (row == null) throw new InvalidOperationException("Item not found.");

            int incoming;
            inventory.GetIncomingQtyByItem().TryGetValue(itemId, out incoming);

            int qty = Math.Max(1, Needed(row, incoming));

            using (var form = new frmNewOrder())
            {
                form.Prefill(itemId, qty);
                form.ShowDialog(owner);
                return form.CreatedOrderId;
            }
        }
    }
}