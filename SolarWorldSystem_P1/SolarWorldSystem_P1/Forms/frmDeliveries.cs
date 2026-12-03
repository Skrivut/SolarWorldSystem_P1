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
    /// The Delivery module: every pickup in a list on the left (grouped by stage), and the selected pickup on the right
    /// with its buttons. Staff and owner see the full purchase-order document. The driver sees a simple, large pickup card.
    /// Built in code (no designer file).
    /// </summary>
    public class frmDeliveries : Form
    {
        private static readonly string[] BucketNames = { "Waiting for the driver", "On the way", "At the office", "Received", "Cancelled" };

        private readonly DeliveryService _deliveries = new DeliveryService();
        private readonly PurchaseDocumentService _poDocuments = new PurchaseDocumentService();
        private readonly FlowLayoutPanel _list = new FlowLayoutPanel();
        private readonly PoDocumentView _poDetail = new PoDocumentView();
        private readonly PickupCard _pickup = new PickupCard();
        private readonly ActionBar _actions = new ActionBar();
        private readonly Label _count = new Label();
        private readonly ComboBox _filter = new ComboBox();
        private readonly TextBox _search = new TextBox();
        private readonly ToolTip _tip = new ToolTip();
        private List<Delivery> _all = new List<Delivery>();
        private Dictionary<int, string> _poNumbers = new Dictionary<int, string>();
        private int? _selectedId;
        private string _notice;

        public frmDeliveries()
        {
            Text = "Delivery";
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

            _poDetail.Dock = DockStyle.Fill;
            _poDetail.BackColor = Theme.Canvas;
            _pickup.Dock = DockStyle.Fill;
            _pickup.Visible = false;
            _actions.Dock = DockStyle.Top;
            _actions.ActionCompleted += (s, e) => OnActionCompleted();
            var right = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Canvas };
            right.Controls.Add(_poDetail);
            right.Controls.Add(_pickup);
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
            header.Controls.Add(new Label { Text = "Delivery", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(24, 16) });

            _count.Font = Theme.Small;
            _count.ForeColor = Theme.Muted;
            _count.AutoSize = true;
            _count.Location = new Point(24, 56);
            header.Controls.Add(_count);

            var refresh = new Label { Text = "Refresh", Font = Theme.Small, ForeColor = Theme.Navy, AutoSize = true, Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(400 - 24 - 44, 56) };
            refresh.Click += (s, e) => Reload();
            header.Controls.Add(refresh);

            _filter.DropDownStyle = ComboBoxStyle.DropDownList;
            _filter.FlatStyle = FlatStyle.Flat;
            _filter.Location = new Point(24, 90);
            _filter.Width = 170;
            _filter.Items.Add("All stages");
            foreach (var name in BucketNames) _filter.Items.Add(name);
            _filter.SelectedIndex = 0;
            _filter.SelectedIndexChanged += (s, e) => ApplyFilter();
            header.Controls.Add(_filter);

            _search.BorderStyle = BorderStyle.FixedSingle;
            _search.Location = new Point(206, 90);
            _search.Width = 170;
            _search.TextChanged += (s, e) => ApplyFilter();
            _tip.SetToolTip(_search, "Search by pickup number, PO number or driver");
            header.Controls.Add(_search);

            left.Controls.Add(_list);
            left.Controls.Add(header);
        }

        // ----- Loading and showing the list -----

        private void Reload()
        {
            try
            {
                _all = _deliveries.GetDeliveries(null);
                _poNumbers = _deliveries.GetOrderNumbers();
            }
            catch (Exception ex)
            {
                _all = new List<Delivery>();
                Message("Could not load the pickups.\r\n" + ex.Message);
            }
            ApplyFilter();

            if (_selectedId.HasValue && _all.Any(d => d.DeliveryId == _selectedId.Value)) ShowDetail(_selectedId.Value);
            else
            {
                _selectedId = null;
                Message("Select a pickup from the list.");
                _actions.Set("", new List<ActionDef>());
            }
        }

        private string PoNo(int purchaseOrderId)
        {
            string n;
            return _poNumbers.TryGetValue(purchaseOrderId, out n) ? n : "PO";
        }

        private void ApplyFilter()
        {
            string q = _search.Text.Trim().ToLower();
            int bucketFilter = _filter.SelectedIndex - 1;

            var rows = _all.Where(d => (bucketFilter < 0 || Bucket(d.Status) == bucketFilter) &&
                                       (q.Length == 0 || (d.DeliveryNumber + " " + PoNo(d.PurchaseOrderId) + " " + d.DriverName).ToLower().Contains(q)))
                           .ToList();
            _count.Text = rows.Count + " pickups";

            _list.SuspendLayout();
            foreach (Control c in _list.Controls.Cast<Control>().ToList()) c.Dispose();

            for (int b = 0; b < BucketNames.Length; b++)
            {
                var group = rows.Where(d => Bucket(d.Status) == b).OrderByDescending(d => d.DeliveryId).ToList();
                if (group.Count == 0) continue;

                _list.Controls.Add(new GroupHeader(BucketNames[b], group.Count));
                foreach (var d in group)
                {
                    var item = new InboxItem
                    {
                        Group = DotFor(b),
                        Kind = "Delivery",
                        Id = d.DeliveryId,
                        Title = d.DeliveryNumber + " \u00b7 " + PoNo(d.PurchaseOrderId),
                        Subtitle = StageText(d.Status) + (d.ExpectedDate.HasValue ? " \u00b7 expected " + d.ExpectedDate.Value.ToString("d MMM") : ""),
                        Since = d.PickedUpDate ?? d.ExpectedDate,
                        Status = d.Status
                    };
                    var row = new InboxRow(item);
                    row.RowClicked += OnRowClicked;
                    if (_selectedId == d.DeliveryId) row.IsSelected = true;
                    _list.Controls.Add(row);
                }
            }

            if (rows.Count == 0)
                _list.Controls.Add(new Label { Text = "No pickups match.", ForeColor = Theme.Muted, Font = Theme.Body, Height = 60, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0) });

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

        // ----- The right side -----

        private void ShowDetail(int deliveryId)
        {
            var d = _all.FirstOrDefault(x => x.DeliveryId == deliveryId);
            if (d == null) { Message("This pickup was not found."); return; }
            try
            {
                string po = PoNo(d.PurchaseOrderId);
                if (Permissions.IsDriver)
                {
                    _poDetail.Visible = false;
                    _pickup.Visible = true;
                    _pickup.ShowPickup(d, po, StageText(d.Status), _deliveries.GetReceivableLines(deliveryId));
                }
                else
                {
                    _pickup.Visible = false;
                    _poDetail.Visible = true;
                    _poDetail.ShowDocument(_poDocuments.GetPurchaseOrderDocument(d.PurchaseOrderId));
                }
                _actions.Set("Delivery / " + d.DeliveryNumber, BuildActions(d, po));
            }
            catch (Exception ex)
            {
                Message("Could not open this pickup.\r\n" + ex.Message);
                _actions.Set("", new List<ActionDef>());
            }
        }

        // Shows plain text in whichever view this role uses.
        private void Message(string text)
        {
            if (Permissions.IsDriver) { _poDetail.Visible = false; _pickup.Visible = true; _pickup.ShowMessage(text); }
            else { _pickup.Visible = false; _poDetail.Visible = true; _poDetail.ShowMessage(text); }
        }

        // ----- Action buttons for the selected pickup -----

        private List<ActionDef> BuildActions(Delivery d, string po)
        {
            var list = new List<ActionDef>();
            int id = d.DeliveryId;
            string no = d.DeliveryNumber;

            switch (d.Status)
            {
                case "Pending":
                    if (Permissions.CanCancelPickup)
                        list.Add(Act("Cancel pickup", "danger", () => Confirm("Cancel the pickup " + no + "?",
                            () => { _deliveries.Cancel(id); _notice = no + " cancelled."; })));
                    if (Permissions.CanDoPickups)
                        list.Add(Act("Mark as picked up", "primary", () => AskText("Picked up " + no, "Type the supplier's delivery receipt (DR) number:",
                            dr => { _deliveries.PickUp(id, dr); _notice = no + " picked up."; })));
                    break;

                case "PickedUp":
                    if (Permissions.CanDoPickups)
                        list.Add(Act("Mark as delivered", "primary", () => Confirm("Confirm the goods for " + no + " are at the office or warehouse?",
                            () => { _deliveries.DeliverToOffice(id); _notice = no + " delivered to the office."; })));
                    break;

                case "Delivered":
                    if (Permissions.CanReceiveGoods)
                        list.Add(Act("Receive goods", "primary", () => OpenReceive(d, po)));
                    break;
            }
            return list;
        }

        private bool OpenReceive(Delivery d, string po)
        {
            using (var form = new frmReceive(d.DeliveryId, d.DeliveryNumber + "  \u00b7  " + po))
            {
                if (form.ShowDialog(this) != DialogResult.OK) return false;
                _notice = "Receiving report " + form.ReportNumber + " saved.";
                return true;
            }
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

        // Asks for one line of text (used for the DR number). Cancelling does nothing.
        private bool AskText(string title, string prompt, Action<string> doIt)
        {
            string text = ReasonDialog.Ask(this, title, prompt);
            if (text == null) return false;
            doIt(text);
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
                case "Pending": return 0;
                case "PickedUp": return 1;
                case "Delivered": return 2;
                case "Received": return 3;
                default: return 4;   // Cancelled and anything unexpected
            }
        }

        // Only used to choose the colour of the dot on each row.
        private static InboxGroup DotFor(int bucket)
        {
            switch (bucket)
            {
                case 0:
                case 2: return InboxGroup.OwnerApprovals;     // amber: someone needs to act
                case 3: return InboxGroup.ReadyForIssuance;   // green
                default: return InboxGroup.PendingDeliveries; // hollow
            }
        }

        private static string StageText(string status)
        {
            switch (status)
            {
                case "Pending": return "Waiting for the driver";
                case "PickedUp": return "On the way to the office";
                case "Delivered": return "At the office \u00b7 receiving report due";
                case "Received": return "Received";
                case "Cancelled": return "Cancelled";
                default: return status;
            }
        }
    }

    /// <summary>
    /// A simple, large pickup card for the driver: where to collect, where to deliver and what to take.
    /// The driver does not see purchase-order prices or approvals.
    /// </summary>
    internal class PickupCard : Panel
    {
        private readonly FlowLayoutPanel _flow = new FlowLayoutPanel();

        public PickupCard()
        {
            BackColor = Theme.Canvas;
            _flow.Dock = DockStyle.Fill;
            _flow.FlowDirection = FlowDirection.TopDown;
            _flow.WrapContents = false;
            _flow.AutoScroll = true;
            _flow.Padding = new Padding(40, 32, 40, 32);
            _flow.BackColor = Theme.Canvas;
            Controls.Add(_flow);
        }

        public void ShowMessage(string text)
        {
            Clear();
            Add(text, Theme.Body, Theme.Muted, 0);
        }

        public void ShowPickup(Delivery d, string poNumber, string stage, List<ReceiveLineView> lines)
        {
            Clear();
            Add(d.DeliveryNumber, new Font("Segoe UI", 22f, FontStyle.Bold), Theme.Ink, 2);
            Add(poNumber + "  \u00b7  " + stage, new Font("Segoe UI", 12f), Theme.Muted, 22);

            Add("Pick up from", Theme.Small, Theme.Muted, 0);
            Add(string.IsNullOrWhiteSpace(d.PickupAddress) ? "Address not set" : d.PickupAddress, new Font("Segoe UI", 14f, FontStyle.Bold), Theme.Ink, 18);

            Add("Deliver to", Theme.Small, Theme.Muted, 0);
            Add(d.DeliveryAddress, new Font("Segoe UI", 14f, FontStyle.Bold), Theme.Ink, 18);

            if (d.ExpectedDate.HasValue)
            {
                Add("Expected", Theme.Small, Theme.Muted, 0);
                Add(d.ExpectedDate.Value.ToString("d MMM yyyy"), new Font("Segoe UI", 12f), Theme.Ink, 18);
            }
            if (!string.IsNullOrWhiteSpace(d.SupplierDrNumber))
            {
                Add("Supplier receipt (DR)", Theme.Small, Theme.Muted, 0);
                Add(d.SupplierDrNumber, new Font("Segoe UI", 12f), Theme.Ink, 18);
            }

            Add("Items to collect", Theme.Small, Theme.Muted, 2);
            foreach (var l in lines.Where(x => x.QtyRemaining > 0))
                Add(l.QtyRemaining + " \u00d7 " + l.ItemName, new Font("Segoe UI", 13f), Theme.Ink, 4);
        }

        private void Clear()
        {
            foreach (Control c in _flow.Controls.Cast<Control>().ToList()) c.Dispose();
        }

        private void Add(string text, Font font, Color color, int spaceBelow)
        {
            _flow.Controls.Add(new Label { Text = text, Font = font, ForeColor = color, AutoSize = true, Margin = new Padding(0, 0, 0, spaceBelow) });
        }
    }
}