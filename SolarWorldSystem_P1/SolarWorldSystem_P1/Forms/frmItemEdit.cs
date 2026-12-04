using System;
using System.Drawing;
using System.Windows.Forms;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// Add a new stock item or change an item's settings (name, unit, tag, scarce flag, reorder point, max level).
    /// Quantities on hand are NOT edited here: they change when goods are received and issued.
    /// It calls InventoryService.SaveItem, which checks every rule. Built in code (no designer file).
    /// </summary>
    public class frmItemEdit : Form
    {
        private readonly InventoryService _inventory = new InventoryService();
        private readonly int _itemId;
        private readonly TextBox _code = new TextBox();
        private readonly TextBox _name = new TextBox();
        private readonly TextBox _unit = new TextBox();
        private readonly ComboBox _tag = new ComboBox();
        private readonly CheckBox _scarce = new CheckBox();
        private readonly NumericUpDown _reorder = new NumericUpDown();
        private readonly NumericUpDown _max = new NumericUpDown();
        private readonly NumericUpDown _initial = new NumericUpDown();

        /// <summary>The code of the saved item (upper case), so the screen can select it.</summary>
        public string SavedCode { get; private set; }

        public frmItemEdit(int itemId)
        {
            _itemId = itemId;
            Text = itemId == 0 ? "New item" : "Edit item";
            ClientSize = new Size(520, 470);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            BuildLayout();
            Load += (s, e) => LoadItem();
        }

        private void Caption(string text, int x, int y)
        {
            Controls.Add(new Label { Text = text, AutoSize = true, Location = new Point(x, y), ForeColor = Theme.Muted, Font = Theme.Small });
        }

        private void BuildLayout()
        {
            Controls.Add(new Label { Text = _itemId == 0 ? "New item" : "Edit item", Font = new Font("Segoe UI", 15f, FontStyle.Bold), ForeColor = Theme.Ink, AutoSize = true, Location = new Point(28, 20) });

            Caption("Item code", 28, 70);
            _code.BorderStyle = BorderStyle.FixedSingle; _code.Location = new Point(28, 92); _code.Width = 220;
            Controls.Add(_code);

            Caption("Unit (pcs, m, pairs ...)", 268, 70);
            _unit.BorderStyle = BorderStyle.FixedSingle; _unit.Location = new Point(268, 92); _unit.Width = 224;
            Controls.Add(_unit);

            Caption("Item name", 28, 130);
            _name.BorderStyle = BorderStyle.FixedSingle; _name.Location = new Point(28, 152); _name.Width = 464;
            Controls.Add(_name);

            Caption("Stock tag", 28, 190);
            _tag.DropDownStyle = ComboBoxStyle.DropDownList; _tag.FlatStyle = FlatStyle.Flat;
            _tag.Location = new Point(28, 212); _tag.Width = 220;
            _tag.Items.AddRange(new object[] { "Project", "For sale" });
            _tag.SelectedIndex = 0;
            Controls.Add(_tag);

            _scarce.Text = "Scarce item (ordered in bulk)";
            _scarce.AutoSize = true; _scarce.Location = new Point(268, 214);
            Controls.Add(_scarce);

            Caption("Reorder point", 28, 256);
            _reorder.Minimum = 0; _reorder.Maximum = 1000000; _reorder.Location = new Point(28, 278); _reorder.Width = 220;
            Controls.Add(_reorder);

            Caption("Maximum stock level", 268, 256);
            _max.Minimum = 0; _max.Maximum = 1000000; _max.Location = new Point(268, 278); _max.Width = 224;
            Controls.Add(_max);

            if (_itemId == 0)
            {
                Caption("Starting quantity on hand", 28, 322);
                _initial.Minimum = 0; _initial.Maximum = 1000000; _initial.Location = new Point(28, 344); _initial.Width = 220;
                Controls.Add(_initial);
            }
            else
            {
                Controls.Add(new Label
                {
                    Text = "Quantities change when goods are received or issued, so they are not edited here.",
                    AutoSize = false,
                    Size = new Size(464, 40),
                    Location = new Point(28, 322),
                    ForeColor = Theme.Muted,
                    Font = Theme.Small
                });
            }

            Controls.Add(new Label
            {
                Text = "For scarce items the maximum level must be higher than the reorder point.",
                AutoSize = false,
                Size = new Size(464, 20),
                Location = new Point(28, 392),
                ForeColor = Theme.Muted,
                Font = Theme.Small
            });

            var cancel = new Button { Text = "Cancel", Size = new Size(100, 34), Location = new Point(28, 424), DialogResult = DialogResult.Cancel };
            var save = new Button { Text = "Save item", Size = new Size(120, 34), Location = new Point(372, 424) };
            Theme.StyleGhostButton(cancel);
            Theme.StylePrimaryButton(save);
            save.Click += (s, e) => Save();
            CancelButton = cancel;
            Controls.Add(cancel);
            Controls.Add(save);
        }

        private void LoadItem()
        {
            if (_itemId == 0) return;
            try
            {
                var item = _inventory.GetItemById(_itemId);
                _code.Text = item.ItemCode;
                _name.Text = item.ItemName;
                _unit.Text = item.Unit;
                _tag.SelectedIndex = item.StockTag == "ForSale" ? 1 : 0;
                _scarce.Checked = item.IsScarce;
                _reorder.Value = item.ReorderPoint;
                _max.Value = item.MaxStockLevel;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                DialogResult = DialogResult.Cancel;
            }
        }

        private void Save()
        {
            try
            {
                _inventory.SaveItem(_itemId, _code.Text, _name.Text, _unit.Text,
                                    _tag.SelectedIndex == 1 ? "ForSale" : "Project",
                                    (int)_initial.Value, _scarce.Checked, (int)_reorder.Value, (int)_max.Value);
                SavedCode = _code.Text.Trim().ToUpper();
                DialogResult = DialogResult.OK;
            }
            catch (Exception ex)
            {
                // The service explains what to fix (a duplicate code, a missing name, scarce level rules ...).
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}