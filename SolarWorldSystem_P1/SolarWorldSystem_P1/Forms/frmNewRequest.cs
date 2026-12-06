using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using SolarWorldERP.Data;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// The requisition pop-up. Opened normally (new frmNewRequest()) it creates a new requisition.
    /// Opened with an id (new frmNewRequest(rfId)) it revises a requisition the owner returned and resubmits it,
    /// and it shows the owner's note at the top. For every line it shows how much stock is free and how much is short,
    /// so staff see the shortage before they submit. Built in code (no designer file).
    /// </summary>
    public class frmNewRequest : Form
    {
        private readonly RequisitionService _service = new RequisitionService();
        private readonly int? _editRfId;
        private readonly Label _title = new Label();
        private readonly Label _note = new Label();
        private readonly TextBox _requestedBy = new TextBox();
        private readonly TextBox _project = new TextBox();
        private readonly ComboBox _tag = new ComboBox();
        private readonly DateTimePicker _requiredDate = new DateTimePicker();
        private readonly ComboBox _item = new ComboBox();
        private readonly Label _avail = new Label();
        private readonly NumericUpDown _qty = new NumericUpDown();
        private readonly DataGridView _grid = new DataGridView();
        private readonly Label _short = new Label();
        private List<Item> _items = new List<Item>();

        private class ItemChoice { public Item Item { get; set; } public string Text { get; set; } }
        private class LineTag { public int ItemId; }

        /// <summary>Starts a blank form for a new requisition.</summary>
        public frmNewRequest() : this((int?)null) { }

        /// <summary>Starts the form to revise a returned requisition with this id.</summary>
        public frmNewRequest(int rfId) : this((int?)rfId) { }

        private frmNewRequest(int? editRfId)
        {
            _editRfId = editRfId;
            bool revising = editRfId.HasValue;
            int top = revising ? 122 : 64;

            Text = revising ? "Revise requisition" : "New requisition";
            ClientSize = new Size(700, top + 604);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            BuildLayout(top, revising);
            Load += (s, e) => LoadData();
        }

        // ----- Layout -----

        private void Caption(string text, int x, int y, bool bold = false)
        {
            Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(x, y), ForeColor = bold ? Theme.Ink : Theme.Muted, Font = bold ? Theme.Bold : Theme.Small });
        }

        private void BuildLayout(int top, bool revising)
        {
            _title.Text = revising ? "Revise requisition" : "New requisition";
            _title.Font = new Font("Segoe UI", 15f, FontStyle.Bold);
            _title.ForeColor = Theme.Ink;
            _title.AutoSize = true;
            _title.Location = new Point(28, 20);
            Controls.Add(_title);

            if (revising)
            {
                _note.AutoSize = false;
                _note.Location = new Point(28, 62);
                _note.Size = new Size(644, 48);
                _note.BackColor = Theme.AmberTint;
                _note.ForeColor = Theme.AmberText;
                _note.Font = Theme.Small;
                _note.Padding = new Padding(12, 8, 12, 8);
                Controls.Add(_note);
            }

            Caption("Requested by", 28, top);
            _requestedBy.BorderStyle = BorderStyle.FixedSingle; _requestedBy.Location = new Point(28, top + 22); _requestedBy.Width = 300;
            Controls.Add(_requestedBy);

            Caption("Purpose (project or sale)", 348, top);
            _project.BorderStyle = BorderStyle.FixedSingle; _project.Location = new Point(348, top + 22); _project.Width = 324;
            Controls.Add(_project);

            Caption("Stock rule", 28, top + 60);
            _tag.DropDownStyle = ComboBoxStyle.DropDownList;
            _tag.FlatStyle = FlatStyle.Flat;
            _tag.Location = new Point(28, top + 82);
            _tag.Width = 300;
            _tag.Items.AddRange(new object[] { "Project stock only", "For-sale stock only (retail)" });
            _tag.SelectedIndex = 0;
            Controls.Add(_tag);

            Caption("Required date", 348, top + 60);
            _requiredDate.Format = DateTimePickerFormat.Short;
            _requiredDate.ShowCheckBox = true;
            _requiredDate.Value = DateTime.Today.AddDays(7);
            _requiredDate.Checked = true;
            _requiredDate.Location = new Point(348, top + 82);
            _requiredDate.Width = 200;
            Controls.Add(_requiredDate);

            int yItems = top + 128;
            Caption("Items", 28, yItems, true);
            _item.DropDownStyle = ComboBoxStyle.DropDownList;
            _item.FlatStyle = FlatStyle.Flat;
            _item.Location = new Point(28, yItems + 24);
            _item.Width = 340;
            _item.DisplayMember = "Text";
            Controls.Add(_item);

            _avail.AutoSize = true; _avail.Font = Theme.Small; _avail.ForeColor = Theme.Muted;
            _avail.Location = new Point(28, yItems + 54);
            Controls.Add(_avail);

            Caption("Qty", 388, yItems + 6);
            _qty.Minimum = 1; _qty.Maximum = 1000000; _qty.Value = 1;
            _qty.Location = new Point(388, yItems + 24); _qty.Width = 80;
            Controls.Add(_qty);

            var add = new Button { Text = "Add item", Size = new Size(100, 28), Location = new Point(480, yItems + 22) };
            Theme.StyleGhostButton(add);
            add.Click += (s, e) => AddItem();
            Controls.Add(add);

            _grid.Location = new Point(28, yItems + 80);
            _grid.Size = new Size(644, 280);
            Theme.StyleGrid(_grid);
            _grid.ReadOnly = false;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            _grid.Columns.Add("item", "ITEM");
            _grid.Columns.Add("qty", "QTY");
            _grid.Columns.Add("avail", "FREE STOCK");
            _grid.Columns.Add("short", "SHORT");
            _grid.Columns[0].ReadOnly = true;
            _grid.Columns[2].ReadOnly = true;
            _grid.Columns[3].ReadOnly = true;
            _grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            for (int i = 1; i <= 3; i++)
            {
                _grid.Columns[i].Width = 110;
                _grid.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            _grid.CellEndEdit += (s, e) => { RecalcRow(_grid.Rows[e.RowIndex]); RecalcSummary(); };
            _grid.DataError += (s, e) => e.ThrowException = false;
            Controls.Add(_grid);

            var remove = new Button { Text = "Remove selected", Size = new Size(150, 28), Location = new Point(28, yItems + 368) };
            Theme.StyleGhostButton(remove);
            remove.Click += (s, e) => RemoveSelected();
            Controls.Add(remove);

            _short.AutoSize = false;
            _short.TextAlign = ContentAlignment.MiddleRight;
            _short.Font = Theme.Small;
            _short.ForeColor = Theme.Red;
            _short.Location = new Point(190, yItems + 368);
            _short.Size = new Size(482, 28);
            Controls.Add(_short);

            var cancel = new Button { Text = "Cancel", Size = new Size(100, 34), Location = new Point(28, yItems + 420), DialogResult = DialogResult.Cancel };
            var submit = new Button { Text = revising ? "Resubmit requisition" : "Submit requisition", Size = new Size(190, 34), Location = new Point(482, yItems + 420) };
            Theme.StyleGhostButton(cancel);
            Theme.StylePrimaryButton(submit);
            submit.Click += (s, e) => Submit();
            CancelButton = cancel;
            Controls.Add(cancel);
            Controls.Add(submit);
        }

        // ----- Loading -----

        private string SelectedTag { get { return _tag.SelectedIndex == 1 ? RequisitionService.ForSaleTag : RequisitionService.ProjectTag; } }

        private void LoadData()
        {
            try
            {
                if (_editRfId.HasValue)
                    LoadExisting(_editRfId.Value);
                else
                    ReloadItemsForTag();

                _item.SelectedIndexChanged += (s, e) => ShowAvailability();
                _tag.SelectedIndexChanged += (s, e) => OnTagChanged();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not load the form.\r\n" + ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ReloadItemsForTag()
        {
            _items = _service.GetRequestableItems(SelectedTag);
            _item.DataSource = _items.Select(i => new ItemChoice { Item = i, Text = i.ItemCode + " - " + i.ItemName }).ToList();
            ShowAvailability();
        }

        private void OnTagChanged()
        {
            if (_grid.Rows.Count > 0) _grid.Rows.Clear();
            ReloadItemsForTag();
            RecalcSummary();
        }

        // Revise mode: fills the form from the returned requisition and shows the owner's note.
        private void LoadExisting(int rfId)
        {
            var rf = _service.GetRequisition(rfId);
            _title.Text = "Revise " + rf.RfNumber;
            Text = "Revise " + rf.RfNumber;
            _requestedBy.Text = rf.RequestedBy;
            _project.Text = rf.ProjectName;
            _tag.SelectedIndex = rf.StockTag == RequisitionService.ForSaleTag ? 1 : 0;
            if (rf.RequiredDate.HasValue)
            {
                _requiredDate.Value = rf.RequiredDate.Value;
                _requiredDate.Checked = true;
            }
            else
            {
                _requiredDate.Checked = false;
            }
            ReloadItemsForTag();
            _note.Text = string.IsNullOrWhiteSpace(rf.Remarks) ? "This requisition was returned for revision." : "Returned by the owner: " + rf.Remarks;

            foreach (var l in rf.Lines)
            {
                var item = _items.FirstOrDefault(i => i.ItemId == l.ItemId);
                AddRow(l.ItemId, l.ItemCode + " - " + l.ItemName, l.QtyRequested, item == null ? 0 : Free(item));
            }
            RecalcSummary();
        }

        private static int Free(Item item) { return Math.Max(0, item.QtyOnHand - item.QtyReserved); }

        private void ShowAvailability()
        {
            var choice = _item.SelectedItem as ItemChoice;
            _avail.Text = choice == null ? "" : "Free stock: " + Free(choice.Item) + " " + choice.Item.Unit;
        }

        // ----- Item lines -----

        private void AddItem()
        {
            var choice = _item.SelectedItem as ItemChoice;
            if (choice == null) { Warn("Choose an item."); return; }
            int qty = (int)_qty.Value;

            foreach (DataGridViewRow row in _grid.Rows)
            {
                if (((LineTag)row.Tag).ItemId != choice.Item.ItemId) continue;
                int existing;
                int.TryParse(Convert.ToString(row.Cells[1].Value), out existing);
                row.Cells[1].Value = existing + qty;
                RecalcRow(row);
                RecalcSummary();
                _qty.Value = 1;
                return;
            }
            AddRow(choice.Item.ItemId, choice.Text, qty, Free(choice.Item));
            RecalcSummary();
            _qty.Value = 1;
        }

        private void AddRow(int itemId, string text, int qty, int free)
        {
            int i = _grid.Rows.Add(text, qty, free, "-");
            _grid.Rows[i].Tag = new LineTag { ItemId = itemId };
            RecalcRow(_grid.Rows[i]);
        }

        private void RemoveSelected()
        {
            foreach (DataGridViewRow row in _grid.SelectedRows.Cast<DataGridViewRow>().ToList())
                _grid.Rows.Remove(row);
            RecalcSummary();
        }

        // Works out how much of a line is short, from the stock that was free when the form opened.
        private void RecalcRow(DataGridViewRow row)
        {
            int qty, free;
            int.TryParse(Convert.ToString(row.Cells[1].Value), out qty);
            int.TryParse(Convert.ToString(row.Cells[2].Value), out free);
            int shortBy = Math.Max(0, qty - free);
            row.Cells[3].Value = shortBy > 0 ? shortBy.ToString() : "-";
            row.Cells[3].Style.ForeColor = shortBy > 0 ? Theme.Red : Theme.Ink;
        }

        private void RecalcSummary()
        {
            int count = 0;
            foreach (DataGridViewRow row in _grid.Rows)
            {
                int s;
                if (int.TryParse(Convert.ToString(row.Cells[3].Value), out s) && s > 0) count++;
            }
            _short.Text = count == 0 ? "" : count + " item(s) are short. Purchasing orders the shortage once the owner approves.";
        }

        // ----- Saving -----

        private void Submit()
        {
            _grid.EndEdit();
            var lines = new List<SubmitLine>();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                int qty;
                if (!int.TryParse(Convert.ToString(row.Cells[1].Value), out qty) || qty <= 0)
                {
                    Warn("Check the quantity of " + Convert.ToString(row.Cells[0].Value) + ". It must be a whole number above zero.");
                    return;
                }
                lines.Add(new SubmitLine { ItemId = ((LineTag)row.Tag).ItemId, Qty = qty });
            }

            // A new requisition that repeats an open one (same project, same items and quantities) needs a second look.
            if (!_editRfId.HasValue)
            {
                string duplicate = null;
                try { duplicate = FindDuplicate(lines); }
                catch (Exception) { /* the check is only a courtesy; the service still validates everything */ }
                if (duplicate != null &&
                    MessageBox.Show(this, "Requisition " + duplicate + " for the same project already asks for exactly these items and is still open.\r\n\r\nSubmit another one anyway?",
                                    "Possible duplicate", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                    return;
            }

            try
            {
                bool revising = _editRfId.HasValue;
                DateTime? reqDate = _requiredDate.Checked ? (DateTime?)_requiredDate.Value.Date : null;
                var result = revising
                    ? _service.Resubmit(_editRfId.Value, _requestedBy.Text, _project.Text, SelectedTag, reqDate, lines)
                    : _service.Submit(_requestedBy.Text, _project.Text, SelectedTag, reqDate, lines);

                var sb = new StringBuilder();
                sb.AppendLine("Requisition " + result.RfNumber + (revising ? " resubmitted." : " submitted."));
                sb.AppendLine();
                foreach (var l in result.Lines)
                    sb.AppendLine(l.ItemName + ": requested " + l.Requested + ", reserved " + l.Reserved +
                                  (l.Shortage > 0 ? ", SHORT " + l.Shortage : "") + " " + l.Unit);
                if (result.HasShortage)
                {
                    sb.AppendLine();
                    if (!string.IsNullOrEmpty(result.DraftPoNumber))
                        sb.AppendLine("System drafted " + result.DraftPoNumber + " for the shortage. The owner can approve both RF and PO in one decision.");
                    else
                        sb.AppendLine("Some items are short. Purchasing can prepare a PO for the shortage.");
                }
                MessageBox.Show(this, sb.ToString(), "Requisition", MessageBoxButtons.OK, MessageBoxIcon.Information);
                DialogResult = DialogResult.OK;
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(this, ex.Message, "Check your input", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Could not submit", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        // Looks for an open requisition of the same project with the same items and quantities.
        private string FindDuplicate(List<SubmitLine> lines)
        {
            string project = _project.Text.Trim();
            if (project.Length == 0) return null;
            var open = new[] { "Submitted", "Approved", "PendingFulfillment", "ReturnedForRevision" };
            var mine = lines.OrderBy(l => l.ItemId).Select(l => l.ItemId + ":" + l.Qty).ToList();

            foreach (var rf in _service.GetRequisitions(null).Where(r => open.Contains(r.Status) &&
                         string.Equals(r.ProjectName, project, StringComparison.OrdinalIgnoreCase)))
            {
                var theirs = _service.GetRequisition(rf.RfId).Lines.OrderBy(l => l.ItemId).Select(l => l.ItemId + ":" + l.QtyRequested).ToList();
                if (theirs.SequenceEqual(mine)) return rf.RfNumber;
            }
            return null;
        }

        private void Warn(string text)
        {
            MessageBox.Show(this, text, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }
}