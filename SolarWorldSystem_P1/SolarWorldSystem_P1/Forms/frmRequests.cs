using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using SolarWorldERP.Helpers;
using SolarWorldERP.Models;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// The Requests module: every requisition in a list on the left (grouped by status, with a filter and search),
    /// and the selected requisition as a document on the right, with its action buttons.
    /// It is built in code (no designer file) and reuses the Inbox's row, document view and action bar.
    /// </summary>
    public class frmRequests : Form
    {
        private static readonly string[] BucketNames = { "Awaiting approval", "Returned for revision", "In progress", "Fulfilled", "Cancelled" };

        private readonly RequisitionService _requisitions = new RequisitionService();
        private readonly DocumentService _documents = new DocumentService();
        private readonly RequisitionActions _factory;
        private readonly FlowLayoutPanel _list = new FlowLayoutPanel();
        private readonly DocumentView _detail = new DocumentView();
        private readonly ActionBar _actions = new ActionBar();
        private readonly Label _count = new Label();
        private readonly ComboBox _filter = new ComboBox();
        private readonly TextBox _search = new TextBox();
        private readonly ToolTip _tip = new ToolTip();
        private List<RfListRow> _all = new List<RfListRow>();
        private int? _selectedId;

        public frmRequests()
        {
            Text = "Requests";
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            _factory = new RequisitionActions(this);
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

            // Header: the width is set up front so right-anchored controls land correctly
            var header = new Panel { Dock = DockStyle.Top, Size = new Size(400, 132), BackColor = Theme.LeftPane };
            header.Controls.Add(new Label { Text = "Requests", Font = new Font("Segoe UI", 13f, FontStyle.Bold), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(24, 16) });

            _count.Font = Theme.Small;
            _count.ForeColor = Theme.Muted;
            _count.AutoSize = true;
            _count.Location = new Point(24, 56);
            header.Controls.Add(_count);

            var refresh = new Label { Text = "Refresh", Font = Theme.Small, ForeColor = Theme.Navy, AutoSize = true, Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(400 - 24 - 44, 56) };
            refresh.Click += (s, e) => Reload();
            header.Controls.Add(refresh);

            if (Permissions.CanCreateRequisition)
            {
                var btn = new Button { Text = "+ New request", Size = new Size(130, 30), Location = new Point(400 - 24 - 130, 14), Anchor = AnchorStyles.Top | AnchorStyles.Right };
                Theme.StylePrimaryButton(btn);
                btn.Click += (s, e) => NewRequest();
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
            _tip.SetToolTip(_search, "Search by RF number, project or requester");
            header.Controls.Add(_search);

            left.Controls.Add(_list);
            left.Controls.Add(header);
        }

        // ----- Loading and showing the list -----

        private void Reload()
        {
            try { _all = _requisitions.GetRequisitions(null); }
            catch (Exception ex)
            {
                _all = new List<RfListRow>();
                _detail.ShowMessage("Could not load the requisitions.\r\n" + ex.Message);
            }
            ApplyFilter();

            if (_selectedId.HasValue && _all.Any(r => r.RfId == _selectedId.Value)) ShowDetail(_selectedId.Value);
            else
            {
                _selectedId = null;
                _detail.ShowMessage("Select a requisition from the list.");
                _actions.Set("", new List<ActionDef>());
            }
        }

        private void ApplyFilter()
        {
            string q = _search.Text.Trim().ToLower();
            int bucketFilter = _filter.SelectedIndex - 1;   // -1 means all statuses

            var rows = _all.Where(r => (bucketFilter < 0 || Bucket(r.Status) == bucketFilter) &&
                                       (q.Length == 0 || (r.RfNumber + " " + r.ProjectName + " " + r.RequestedBy).ToLower().Contains(q)))
                           .ToList();
            _count.Text = rows.Count + " requests";

            _list.SuspendLayout();
            foreach (Control c in _list.Controls.Cast<Control>().ToList()) c.Dispose();

            for (int b = 0; b < BucketNames.Length; b++)
            {
                var group = rows.Where(r => Bucket(r.Status) == b).OrderByDescending(r => r.DateCreated).ToList();
                if (group.Count == 0) continue;

                _list.Controls.Add(new GroupHeader(BucketNames[b], group.Count));
                foreach (var rf in group)
                {
                    var item = new InboxItem
                    {
                        Group = DotFor(b),
                        Kind = "RF",
                        Id = rf.RfId,
                        Title = rf.RfNumber + " \u00b7 " + rf.ProjectName,
                        Subtitle = StatusText(rf.Status) + " \u00b7 by " + rf.RequestedBy,
                        Since = rf.DateCreated,
                        Status = rf.Status
                    };
                    var row = new InboxRow(item);
                    row.RowClicked += OnRowClicked;
                    if (_selectedId == rf.RfId) row.IsSelected = true;
                    _list.Controls.Add(row);
                }
            }

            if (rows.Count == 0)
                _list.Controls.Add(new Label { Text = "No requisitions match.", ForeColor = Theme.Muted, Font = Theme.Body, Height = 60, TextAlign = ContentAlignment.MiddleCenter, Margin = new Padding(0) });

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

        private void ShowDetail(int rfId)
        {
            try
            {
                var doc = _documents.GetRequisitionDocument(rfId);
                _detail.ShowDocument(doc);
                var actions = _factory.For(doc);
                actions.Insert(0, new ActionDef { Text = "Print", Style = "ghost", Run = () => { _detail.Print(); return false; } });
                _actions.Set("Requests / " + doc.RfNumber, actions);
            }
            catch (Exception ex)
            {
                _detail.ShowMessage("Could not open this requisition.\r\n" + ex.Message);
                _actions.Set("", new List<ActionDef>());
            }
        }

        // ----- Helpers -----

        // Which of the five list groups a status belongs to.
        private static int Bucket(string status)
        {
            switch (status)
            {
                case "Submitted": return 0;
                case "ReturnedForRevision": return 1;
                case "Approved":
                case "PendingFulfillment": return 2;
                case "Fulfilled": return 3;
                default: return 4;   // Cancelled and anything unexpected
            }
        }

        // Only used to choose the colour of the dot on each row.
        private static InboxGroup DotFor(int bucket)
        {
            switch (bucket)
            {
                case 0: return InboxGroup.OwnerApprovals;     // amber
                case 1: return InboxGroup.NeedsRevision;      // red
                case 3: return InboxGroup.ReadyForIssuance;   // green
                default: return InboxGroup.PendingDeliveries; // hollow
            }
        }

        private static string StatusText(string status)
        {
            switch (status)
            {
                case "Submitted": return "Awaiting approval";
                case "ReturnedForRevision": return "Returned for revision";
                case "PendingFulfillment": return "Pending fulfillment";
                default: return status;
            }
        }

        private void NewRequest()
        {
            using (var form = new frmNewRequest())
                form.ShowDialog(this);
            Reload();
        }

        private void OnActionCompleted()
        {
            Reload();
            if (_factory.Notice != null) { _actions.Notice(_factory.Notice); _factory.Notice = null; }
        }
    }
}