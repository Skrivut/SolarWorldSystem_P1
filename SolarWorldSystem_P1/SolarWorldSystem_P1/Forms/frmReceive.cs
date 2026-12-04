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
    /// The receiving report (RR) pop-up: staff check the delivered goods against the purchase order and type,
    /// for each item, how many were accepted and how many were rejected (with the reason and whether to return
    /// or replace them). Only accepted quantities go into stock. Built in code (no designer file).
    /// </summary>
    public class frmReceive : Form
    {
        private readonly DeliveryService _deliveries = new DeliveryService();
        private readonly int _deliveryId;
        private readonly DataGridView _grid = new DataGridView();
        private readonly TextBox _notes = new TextBox();

        /// <summary>The new receiving report number (for example RR-2026-0001) after a successful save.</summary>
        public string ReportNumber { get; private set; }

        public frmReceive(int deliveryId, string heading)
        {
            _deliveryId = deliveryId;
            Text = "Receiving report";
            ClientSize = new Size(900, 560);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            BuildLayout(heading);
            Load += (s, e) => LoadLines();
        }

        private void BuildLayout(string heading)
        {
            Controls.Add(new Label { Text = "Receiving report", Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(28, 20) });
            Controls.Add(new Label { Text = heading, Font = Theme.Body, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(28, 54) });
            Controls.Add(new Label
            {
                Text = "Check the goods against the purchase order and the supplier's receipt. Change the numbers if anything is missing, damaged or wrong.",
                Font = Theme.Small,
                ForeColor = Theme.Muted,
                AutoSize = true,
                Location = new Point(28, 84)
            });

            _grid.Location = new Point(28, 116);
            _grid.Size = new Size(844, 300);
            Theme.StyleGrid(_grid);
            _grid.ReadOnly = false;
            _grid.EditMode = DataGridViewEditMode.EditOnEnter;
            _grid.Columns.Add("item", "ITEM");
            _grid.Columns.Add("ordered", "ORDERED");
            _grid.Columns.Add("so", "RECEIVED BEFORE");
            _grid.Columns.Add("out", "OUTSTANDING");
            _grid.Columns.Add("acc", "ACCEPTED NOW");
            _grid.Columns.Add("rej", "REJECTED NOW");
            _grid.Columns.Add("reason", "REASON (IF REJECTED)");
            var action = new DataGridViewComboBoxColumn { Name = "action", HeaderText = "IF REJECTED", FlatStyle = FlatStyle.Flat };
            action.Items.AddRange("Return", "Replacement");
            _grid.Columns.Add(action);
            foreach (int i in new[] { 0, 1, 2, 3 }) _grid.Columns[i].ReadOnly = true;
            _grid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            foreach (int i in new[] { 1, 2, 3, 4, 5 })
            {
                _grid.Columns[i].Width = 100;
                _grid.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
            _grid.Columns[6].Width = 170;
            _grid.Columns[7].Width = 100;
            _grid.DataError += (s, e) => e.ThrowException = false;
            Controls.Add(_grid);

            Controls.Add(new Label { Text = "Notes (optional)", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(28, 430) });
            _notes.BorderStyle = BorderStyle.FixedSingle;
            _notes.Location = new Point(28, 452);
            _notes.Width = 844;
            Controls.Add(_notes);

            var cancel = new Button { Text = "Cancel", Size = new Size(100, 34), Location = new Point(28, 504), DialogResult = DialogResult.Cancel };
            var save = new Button { Text = "Save receiving report", Size = new Size(190, 34), Location = new Point(682, 504) };
            Theme.StyleGhostButton(cancel);
            Theme.StylePrimaryButton(save);
            save.Click += (s, e) => Save();
            CancelButton = cancel;
            Controls.Add(cancel);
            Controls.Add(save);
        }

        private void LoadLines()
        {
            try
            {
                foreach (var l in _deliveries.GetReceivableLines(_deliveryId))
                {
                    // Accepted starts at everything still outstanding, so a clean delivery is one click.
                    int i = _grid.Rows.Add(l.ItemCode + " - " + l.ItemName, l.QtyOrdered, l.QtyReceived, l.QtyRemaining, l.QtyRemaining, 0, "", "Return");
                    _grid.Rows[i].Tag = l.PurchaseOrderLineId;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Could not load the items.\r\n" + ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void Save()
        {
            _grid.EndEdit();
            var lines = new List<ReceiveInput>();
            foreach (DataGridViewRow row in _grid.Rows)
            {
                int accepted, rejected;
                string name = Convert.ToString(row.Cells[0].Value);
                if (!int.TryParse(Convert.ToString(row.Cells[4].Value), out accepted) ||
                    !int.TryParse(Convert.ToString(row.Cells[5].Value), out rejected))
                {
                    MessageBox.Show(this, "Check the quantities of " + name + ". They must be whole numbers.", "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                lines.Add(new ReceiveInput
                {
                    PurchaseOrderLineId = (int)row.Tag,
                    QtyAccepted = accepted,
                    QtyRejected = rejected,
                    RejectReason = Convert.ToString(row.Cells[6].Value),
                    DiscrepancyAction = Convert.ToString(row.Cells[7].Value)
                });
            }

            try
            {
                ReportNumber = _deliveries.Receive(_deliveryId, lines, _notes.Text);
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                // The service explains what to fix (for example, a reason is needed for a rejected quantity).
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}