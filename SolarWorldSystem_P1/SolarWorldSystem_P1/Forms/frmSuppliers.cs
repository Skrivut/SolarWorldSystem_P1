using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using SolarWorldERP.Data;
using SolarWorldERP.Helpers;
using SolarWorldERP.Services;

namespace SolarWorldERP.Forms
{
    /// <summary>
    /// Supplier list and quoted unit-price manager (opened from Purchasing -> Supplier list, PDF page 11).
    /// </summary>
    public class frmSuppliers : Form
    {
        private readonly PurchasingService _purchasing = new PurchasingService();
        private readonly DataGridView _suppliersGrid = new DataGridView();
        private readonly DataGridView _pricesGrid = new DataGridView();
        private readonly TextBox _name = new TextBox();
        private readonly TextBox _contact = new TextBox();
        private readonly TextBox _address = new TextBox();
        private readonly CheckBox _active = new CheckBox();
        private readonly ComboBox _item = new ComboBox();
        private readonly TextBox _cost = new TextBox();
        private readonly CheckBox _preferred = new CheckBox();
        private readonly Label _mode = new Label();

        private List<Supplier> _suppliers = new List<Supplier>();
        private List<Item> _items = new List<Item>();
        private int _editingSupplierId;

        private class ItemChoice { public int ItemId; public string Text { get; set; } }

        public frmSuppliers()
        {
            Text = "Supplier list & quotations";
            ClientSize = new Size(920, 620);
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            BackColor = Theme.Canvas;
            Font = Theme.Body;
            BuildLayout();
            Load += (s, e) => LoadAll();
        }

        private void BuildLayout()
        {
            Controls.Add(new Label
            {
                Text = "Supplier list & item quotations",
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                ForeColor = Theme.Ink,
                AutoSize = true,
                Location = new Point(24, 16)
            });

            // Left: suppliers table + editor
            _suppliersGrid.Location = new Point(24, 58);
            _suppliersGrid.Size = new Size(430, 260);
            Theme.StyleGrid(_suppliersGrid);
            _suppliersGrid.ReadOnly = true;
            _suppliersGrid.Columns.Add("name", "SUPPLIER");
            _suppliersGrid.Columns.Add("addr", "PICKUP ADDRESS");
            _suppliersGrid.Columns.Add("act", "STATUS");
            _suppliersGrid.Columns[0].Width = 160;
            _suppliersGrid.Columns[1].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _suppliersGrid.Columns[2].Width = 70;
            _suppliersGrid.SelectionChanged += (s, e) => OnSupplierSelected();
            Controls.Add(_suppliersGrid);

            _mode.Text = "New supplier";
            _mode.Font = Theme.Bold;
            _mode.ForeColor = Theme.Ink;
            _mode.AutoSize = true;
            _mode.Location = new Point(24, 330);
            Controls.Add(_mode);

            var btnNew = new Button { Text = "+ New", Size = new Size(76, 26), Location = new Point(378, 326) };
            Theme.StyleGhostButton(btnNew);
            btnNew.Click += (s, e) => PrepareNew();
            Controls.Add(btnNew);

            Controls.Add(new Label { Text = "Supplier name", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(24, 360) });
            _name.BorderStyle = BorderStyle.FixedSingle; _name.Location = new Point(24, 380); _name.Width = 210;
            Controls.Add(_name);

            Controls.Add(new Label { Text = "Contact info", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(244, 360) });
            _contact.BorderStyle = BorderStyle.FixedSingle; _contact.Location = new Point(244, 380); _contact.Width = 210;
            Controls.Add(_contact);

            Controls.Add(new Label { Text = "Pickup address (for driver)", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(24, 416) });
            _address.BorderStyle = BorderStyle.FixedSingle; _address.Location = new Point(24, 436); _address.Width = 430;
            Controls.Add(_address);

            _active.Text = "Active supplier";
            _active.AutoSize = true;
            _active.Location = new Point(24, 474);
            _active.Checked = true;
            Controls.Add(_active);

            var btnSaveSupplier = new Button { Text = "Save supplier", Size = new Size(130, 32), Location = new Point(324, 470) };
            Theme.StylePrimaryButton(btnSaveSupplier);
            btnSaveSupplier.Click += (s, e) => SaveSupplier();
            Controls.Add(btnSaveSupplier);

            // Right: item price quotes for the selected supplier
            Controls.Add(new Label
            {
                Text = "Quoted item prices (used for suggested POs & quotations)",
                Font = Theme.Bold,
                ForeColor = Theme.Ink,
                AutoSize = true,
                Location = new Point(476, 58)
            });

            _pricesGrid.Location = new Point(476, 86);
            _pricesGrid.Size = new Size(420, 290);
            Theme.StyleGrid(_pricesGrid);
            _pricesGrid.ReadOnly = true;
            _pricesGrid.Columns.Add("item", "ITEM");
            _pricesGrid.Columns.Add("cost", "UNIT COST");
            _pricesGrid.Columns.Add("pref", "PREFERRED");
            _pricesGrid.Columns[0].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            _pricesGrid.Columns[1].Width = 100;
            _pricesGrid.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            _pricesGrid.Columns[2].Width = 90;
            Controls.Add(_pricesGrid);

            Controls.Add(new Label { Text = "Item", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(476, 390) });
            _item.DropDownStyle = ComboBoxStyle.DropDownList;
            _item.FlatStyle = FlatStyle.Flat;
            _item.Location = new Point(476, 410);
            _item.Width = 260;
            _item.DisplayMember = "Text";
            Controls.Add(_item);

            Controls.Add(new Label { Text = "Unit cost (PHP)", Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(748, 390) });
            _cost.BorderStyle = BorderStyle.FixedSingle;
            _cost.Location = new Point(748, 410);
            _cost.Width = 148;
            Controls.Add(_cost);

            _preferred.Text = "Preferred supplier for this item";
            _preferred.AutoSize = true;
            _preferred.Location = new Point(476, 448);
            Controls.Add(_preferred);

            var btnRemoveQuote = new Button { Text = "Remove quote", Size = new Size(124, 30), Location = new Point(476, 480) };
            var btnSaveQuote = new Button { Text = "Save quote", Size = new Size(124, 30), Location = new Point(772, 480) };
            Theme.StyleGhostButton(btnRemoveQuote);
            Theme.StylePrimaryButton(btnSaveQuote);
            btnRemoveQuote.Click += (s, e) => RemoveQuote();
            btnSaveQuote.Click += (s, e) => SaveQuote();
            Controls.Add(btnRemoveQuote);
            Controls.Add(btnSaveQuote);

            var close = new Button { Text = "Close", Size = new Size(100, 34), Location = new Point(796, 568), DialogResult = DialogResult.OK };
            Theme.StyleGhostButton(close);
            CancelButton = close;
            Controls.Add(close);
        }

        private void LoadAll()
        {
            try
            {
                _items = _purchasing.GetItems().OrderBy(i => i.ItemName).ToList();
                _item.DataSource = _items.Select(i => new ItemChoice { ItemId = i.ItemId, Text = i.ItemCode + " - " + i.ItemName }).ToList();
                ReloadSuppliers();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void ReloadSuppliers()
        {
            int prev = _editingSupplierId;
            _suppliers = _purchasing.GetSuppliers(false);
            _suppliersGrid.Rows.Clear();
            foreach (var s in _suppliers)
            {
                int i = _suppliersGrid.Rows.Add(s.SupplierName, s.Address ?? "-", s.IsActive ? "Active" : "Inactive");
                _suppliersGrid.Rows[i].Tag = s;
            }
            if (prev > 0)
            {
                foreach (DataGridViewRow r in _suppliersGrid.Rows)
                {
                    if (((Supplier)r.Tag).SupplierId == prev) { r.Selected = true; break; }
                }
            }
            if (_suppliersGrid.Rows.Count == 0) PrepareNew();
        }

        private void OnSupplierSelected()
        {
            if (_suppliersGrid.SelectedRows.Count == 0) return;
            var s = _suppliersGrid.SelectedRows[0].Tag as Supplier;
            if (s == null) return;
            _editingSupplierId = s.SupplierId;
            _mode.Text = "Editing " + s.SupplierName;
            _name.Text = s.SupplierName;
            _contact.Text = s.ContactInfo ?? "";
            _address.Text = s.Address ?? "";
            _active.Checked = s.IsActive;
            LoadPrices();
        }

        private void PrepareNew()
        {
            _suppliersGrid.ClearSelection();
            _editingSupplierId = 0;
            _mode.Text = "New supplier";
            _name.Clear();
            _contact.Clear();
            _address.Clear();
            _active.Checked = true;
            _pricesGrid.Rows.Clear();
            _name.Focus();
        }

        private void LoadPrices()
        {
            _pricesGrid.Rows.Clear();
            if (_editingSupplierId <= 0) return;
            foreach (var p in _purchasing.GetSupplierPrices(_editingSupplierId))
            {
                int i = _pricesGrid.Rows.Add(p.ItemCode + " - " + p.ItemName, "PHP " + p.UnitCost.ToString("N2"), p.IsPreferred ? "Yes" : "-");
                _pricesGrid.Rows[i].Tag = p;
            }
        }

        private void SaveSupplier()
        {
            try
            {
                if (_editingSupplierId == 0)
                {
                    var created = _purchasing.AddSupplier(_name.Text, _contact.Text, _address.Text);
                    _editingSupplierId = created.SupplierId;
                }
                else
                {
                    _purchasing.UpdateSupplier(_editingSupplierId, _name.Text, _contact.Text, _address.Text, _active.Checked);
                }
                ReloadSuppliers();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void SaveQuote()
        {
            if (_editingSupplierId <= 0)
            {
                MessageBox.Show(this, "Select or save a supplier first.", "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var choice = _item.SelectedItem as ItemChoice;
            if (choice == null) return;
            decimal cost;
            if (!decimal.TryParse(_cost.Text.Trim(), NumberStyles.Number, CultureInfo.CurrentCulture, out cost) || cost < 0)
            {
                MessageBox.Show(this, "Enter a valid non-negative unit cost.", "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                _purchasing.SaveSupplierPrice(_editingSupplierId, choice.ItemId, cost, _preferred.Checked);
                _cost.Clear();
                _preferred.Checked = false;
                LoadPrices();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private void RemoveQuote()
        {
            if (_pricesGrid.SelectedRows.Count == 0) return;
            var p = _pricesGrid.SelectedRows[0].Tag as SupplierPriceView;
            if (p == null) return;
            try
            {
                _purchasing.DeleteSupplierPrice(p.PriceId);
                LoadPrices();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "SolarWorld ERP", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }
}
