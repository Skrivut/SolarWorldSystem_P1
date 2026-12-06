using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SolarWorldERP.Data;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// The Purchasing module: every purchase order in a list on the left (grouped by status, with a filter and search),
    /// and the selected order as a document on the right, with its action buttons.
    /// It is built in code (no designer file) and reuses the Inbox's row, action bar and reason dialog.
    /// "+ New order" opens the new-order dialog (frmNewOrder).
    /// </summary>
    public class frmPurchases : Form
    {
        private static readonly string[] BucketNames = { "Draft", "Awaiting approval", "Open", "Completed", "Cancelled" };

        private readonly PurchasingService _purchasing = new PurchasingService();
        private readonly PurchaseDocumentService _documents = new PurchaseDocumentService();
        private readonly FlowLayoutPanel _list = new FlowLayoutPanel();
        private readonly PoDocumentView _detail = new PoDocumentView();
        private readonly ActionBar _actions = new ActionBar();
        private readonly Label _count = new Label();
        private readonly ComboBox _filter = new ComboBox();
        private readonly TextBox _search = new TextBox();
        private readonly ToolTip _tip = new ToolTip();
        private List<PurchaseOrder> _all = new List<PurchaseOrder>();
        private Dictionary<int, string> _suppliers = new Dictionary<int, string>();
        private int? _selectedId;
        private string _notice;

        public frmPurchases()
        {
            Text = "Purchasing";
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
            header.Controls.Add(new Label { Text = "Purchasing", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(24, 16) });

            _count.Font = Theme.Small;
            _count.ForeColor = Theme.Muted;
            _count.AutoSize = true;
            _count.Location = new Point(24, 56);
            header.Controls.Add(_count);

            var refresh = new Label { Text = "Refresh", Font = Theme.Small, ForeColor = Theme.Navy, AutoSize = true, Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(400 - 24 - 44, 56) };
            refresh.Click += (s, e) => Reload();
            header.Controls.Add(refresh);

            if (Permissions.CanManageSuppliers)
            {
                var supBtn = new Button { Text = "Suppliers", Size = new Size(92, 30), Location = new Point(Permissions.CanPreparePurchaseOrders ? 400 - 24 - 120 - 8 - 92 : 400 - 24 - 92, 14), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                Theme.StyleGhostButton(supBtn);
                supBtn.Click += (s, e) => OpenSuppliers();
                header.Controls.Add(supBtn);
            }

            if (Permissions.CanPreparePurchaseOrders)
            {
                var btn = new Button { Text = "+ New order", Size = new Size(120, 30), Location = new Point(400 - 24 - 120, 14), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                Theme.StylePrimaryButton(btn);
                btn.Click += (s, e) => NewOrder();
                header.Controls.Add(btn);
            }

            _filter.DropDownStyle = ComboBoxStyle.DropDownList;
            _filter.FlatStyle = FlatStyle.Flat;
            _filter.Location = new Point(24, 90);
            _filter.Width = 150;
            _filter.Items.Add("All statuses");
            foreach (var name in BucketNames) _filter.Items.Add(name);
            _filter.SelectedIndex = 0;
            _filter.SelectedIndexChanged += (s, e) => ApplyFilter();
            header.Controls.Add(_filter);

            _search.BorderStyle = BorderStyle.FixedSingle;
            _search.Location = new Point(186, 90);
            _search.Width = 190;
            _search.TextChanged += (s, e) => ApplyFilter();
            _tip.SetToolTip(_search, "Search by PO number or supplier");
            header.Controls.Add(_search);

            left.Controls.Add(_list);
            left.Controls.Add(header);
        }

        // ----- Loading and showing the list -----

        private void Reload()
        {
            try
            {
                _all = _purchasing.GetOrders(null);
                _suppliers = _purchasing.GetSuppliers(false).ToDictionary(s => s.SupplierId, s => s.SupplierName);
            }
            catch (Exception ex)
            {
                _all = new List<PurchaseOrder>();
                _detail.ShowMessage("Could not load the purchase orders.\r\n" + ex.Message);
            }
            ApplyFilter();

            if (_selectedId.HasValue && _all.Any(o => o.PurchaseOrderId == _selectedId.Value)) ShowDetail(_selectedId.Value);
            else
            {
                _selectedId = null;
                _detail.ShowMessage("Select a purchase order from the list.");
                _actions.Set("", new List<ActionDef>());
            }
        }

        private string SupplierName(int supplierId)
        {
            string name;
            return _suppliers.TryGetValue(supplierId, out name) ? name : "Supplier";
        }

        private void ApplyFilter()
        {
            string q = _search.Text.Trim().ToLower();
            int bucketFilter = _filter.SelectedIndex - 1;

            var rows = _all.Where(o => (bucketFilter < 0 || Bucket(o.Status) == bucketFilter) &&
                                       (q.Length == 0 || (o.PoNumber + " " + SupplierName(o.SupplierId)).ToLower().Contains(q)))
                           .ToList();
            _count.Text = rows.Count + " orders";

            _list.SuspendLayout();
            foreach (Control c in _list.Controls.Cast<Control>().ToList()) c.Dispose();

            for (int b = 0; b < BucketNames.Length; b++)
            {
                var group = rows.Where(o => Bucket(o.Status) == b).OrderByDescending(o => o.DateCreated).ToList();
                if (group.Count == 0) continue;

                _list.Controls.Add(new GroupHeader(BucketNames[b], group.Count));
                foreach (var po in group)
                {
                    var item = new InboxItem
                    {
                        Group = DotFor(b),
                        Kind = "PO",
                        Id = po.PurchaseOrderId,
                        Title = po.PoNumber + " \u00b7 " + SupplierName(po.SupplierId),
                        Subtitle = StatusText(po.Status),
                        Since = po.DateCreated,
                        Status = po.Status
                    };
                    var row = new InboxRow(item);
                    row.RowClicked += OnRowClicked;
                    if (_selectedId == po.PurchaseOrderId) row.IsSelected = true;
                    _list.Controls.Add(row);
                }
            }

            if (rows.Count == 0)
                _list.Controls.Add(new Label { Text = "No purchase orders match.", ForeColor = Theme.Muted, Font = Theme.Body, Height = 60, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0) });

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

        private void ShowDetail(int purchaseOrderId)
        {
            try
            {
                var doc = _documents.GetPurchaseOrderDocument(purchaseOrderId);
                _detail.ShowDocument(doc);
                _actions.Set("Purchasing / " + doc.PoNumber, BuildActions(doc));
            }
            catch (Exception ex)
            {
                _detail.ShowMessage("Could not open this purchase order.\r\n" + ex.Message);
                _actions.Set("", new List<ActionDef>());
            }
        }

        // ----- Action buttons for the selected order -----

        private List<ActionDef> BuildActions(PoDocument doc)
        {
            var list = new List<ActionDef>();
            int id = doc.PurchaseOrderId;
            string no = doc.PoNumber;

            list.Add(Act("Print", "ghost", () => { _detail.Print(); return false; }));

            switch (doc.Status)
            {
                case "Draft":
                    if (Permissions.CanPreparePurchaseOrders)
                    {
                        list.Add(Act("Cancel order", "danger", () => Confirm("Cancel " + no + "?",
                            () => { _purchasing.Cancel(id); _notice = no + " cancelled."; })));
                        list.Add(Act("Submit for approval", "primary", () => Confirm("Submit " + no + " for the owner's approval?",
                            () => { _purchasing.SubmitForApproval(id); _notice = no + " submitted for approval."; })));
                    }
                    break;

                case "PendingApproval":
                    if (Permissions.CanApprovePurchaseOrders)
                    {
                        list.Add(Act("Reject order", "danger", () => AskReason("Reject " + no, "Why is this purchase order rejected?",
                            r => { _purchasing.Reject(id, r); _notice = no + " rejected."; })));
                        list.Add(Act("Approve order", "primary", () => Confirm("Approve " + no + " and send it to the supplier?",
                            () => { _purchasing.Approve(id); _notice = no + " approved and sent."; })));
                    }
                    else if (Permissions.CanPreparePurchaseOrders)
                    {
                        list.Add(Act("Cancel order", "danger", () => Confirm("Cancel " + no + "?",
                            () => { _purchasing.Cancel(id); _notice = no + " cancelled."; })));
                    }
                    break;

                case "Ordered":
                case "PartiallyReceived":
                    if (doc.Status == "Ordered" && Permissions.CanPreparePurchaseOrders)
                        list.Add(Act("Cancel order", "danger", () => Confirm("Cancel " + no + "? Pickups the driver has not started are cancelled too.",
                            () => { _purchasing.Cancel(id); _notice = no + " cancelled."; })));
                    if (Permissions.CanFollowUpSupplier && doc.Outstanding > 0 && !doc.HasActivePickup)
                        list.Add(Act("Follow up supplier", "primary", () => Confirm("Send the driver again for the balance of " + no + "?",
                            () => { _purchasing.FollowUp(id, null); _notice = "New pickup created for " + no + "."; })));
                    break;
            }

            if (doc.PaymentStatus == "Unpaid" && Permissions.CanMarkPaid)
                list.Add(Act("Mark as paid", "ghost", () => Confirm("Mark " + no + " as paid (manual supplier payment)?",
                    () => { _purchasing.MarkAsPaid(id); _notice = no + " marked as paid."; })));

            return list;
        }

        private static ActionDef Act(string text, string style, Func<bool> run)
        {
            return new ActionDef { Text = text, Style = style, Run = run };
        }

        private bool Confirm(string question, Action doIt)
        {
            if (MessageBox.Show(this, question, "SolarWorld ERP", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return false;
            doIt();
            return true;
        }

        private bool AskReason(string title, string prompt, Action<string> doIt)
        {
            string reason = ReasonDialog.Ask(this, title, prompt);
            if (reason == null) return false;
            doIt(reason);
            return true;
        }

        private void OnActionCompleted()
        {
            Reload();
            if (_notice != null) { _actions.Notice(_notice); _notice = null; }
        }

        // ----- Helpers -----

        private static int Bucket(string status)
        {
            switch (status)
            {
                case "Draft": return 0;
                case "PendingApproval": return 1;
                case "Ordered":
                case "PartiallyReceived": return 2;
                case "Completed": return 3;
                default: return 4;   // Cancelled and anything unexpected
            }
        }

        // Only used to choose the colour of the dot on each row.
        private static InboxGroup DotFor(int bucket)
        {
            switch (bucket)
            {
                case 1: return InboxGroup.OwnerApprovals;     // amber
                case 3: return InboxGroup.ReadyForIssuance;   // green
                default: return InboxGroup.PendingDeliveries; // hollow
            }
        }

        private static string StatusText(string status)
        {
            switch (status)
            {
                case "PendingApproval": return "Awaiting owner approval";
                case "PartiallyReceived": return "Partly received";
                default: return status;
            }
        }

        /// <summary>Opens the new-order dialog, then refreshes the list and selects the new order.</summary>
        private void NewOrder()
        {
            using (var form = new frmNewOrder())
            {
                form.ShowDialog(this);
                if (form.CreatedOrderId.HasValue) _selectedId = form.CreatedOrderId;
            }
            Reload();
        }

        private void OpenSuppliers()
        {
            using (var form = new frmSuppliers())
                form.ShowDialog(this);
            Reload();
        }
    }
}