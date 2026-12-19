using System;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;

using Mfb.Gui.Common;

namespace Mfb.Gui.Controls
{
    /// <summary>
    /// 64 字节寄存器文件表格（I2C / SPI 从机共用）：
    /// 地址 00~3F，值按 HEX 显示并可直接编辑；编辑完成后触发 ValueEdited。
    /// </summary>
    public class RegisterGrid : UserControl
    {
        private readonly DataGridView _grid;
        private readonly byte[] _values = new byte[64];
        private bool _loading;

        /// <summary>用户把第 index 个寄存器改成了 value。</summary>
        public event Action<int, byte> ValueEdited;

        public RegisterGrid()
        {
            BackColor = Theme.SurfaceAlt;

            _grid = new DataGridView();
            _grid.Dock = DockStyle.Fill;
            _grid.AllowUserToAddRows = false;
            _grid.AllowUserToDeleteRows = false;
            _grid.AllowUserToResizeRows = false;
            _grid.AllowUserToResizeColumns = false;
            _grid.RowHeadersVisible = false;
            _grid.ColumnHeadersVisible = true;
            /* 表头高度随字体/DPI 自动适应，避免 200% DPI 下“地址 / 值 (HEX)”被裁掉 */
            _grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            _grid.BackgroundColor = Theme.SurfaceAlt;
            _grid.BorderStyle = BorderStyle.None;
            _grid.EnableHeadersVisualStyles = false;
            _grid.GridColor = Theme.Border;
            _grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            _grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            _grid.MultiSelect = false;
            _grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
            _grid.ScrollBars = ScrollBars.Vertical;

            _grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Surface;
            _grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.SurfaceTextDim;
            _grid.ColumnHeadersDefaultCellStyle.Font = Theme.SmallFontBold;
            _grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Surface;
            _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(4, 3, 4, 3);
            _grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;

            _grid.DefaultCellStyle.BackColor = Theme.SurfaceAlt;
            _grid.DefaultCellStyle.ForeColor = Theme.SurfaceText;
            _grid.DefaultCellStyle.SelectionBackColor = Theme.Accent;
            _grid.DefaultCellStyle.SelectionForeColor = Color.FromArgb(8, 19, 29);
            _grid.DefaultCellStyle.Font = Theme.MonoSmallFont;
            int rowHeight = System.Math.Max(22, Theme.MonoSmallFont.Height + 10);
            _grid.RowTemplate.Height = rowHeight;

            DataGridViewTextBoxColumn addrColumn = new DataGridViewTextBoxColumn();
            addrColumn.HeaderText = "地址";
            addrColumn.ReadOnly = true;
            addrColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
            addrColumn.FillWeight = 36F;
            addrColumn.DefaultCellStyle.ForeColor = Theme.SurfaceTextDim;
            addrColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(addrColumn);

            DataGridViewTextBoxColumn valueColumn = new DataGridViewTextBoxColumn();
            valueColumn.HeaderText = "值 (HEX)";
            valueColumn.SortMode = DataGridViewColumnSortMode.NotSortable;
            valueColumn.FillWeight = 64F;
            valueColumn.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            _grid.Columns.Add(valueColumn);

            _grid.Rows.Add(64);
            for (int index = 0; index < 64; index++)
            {
                _values[index] = 0xFF;
                _grid.Rows[index].Cells[0].Value = index.ToString("X2");
                _grid.Rows[index].Cells[1].Value = "FF";
                _grid.Rows[index].Height = rowHeight;
            }

            _grid.CellEndEdit += OnCellEndEdit;
            Controls.Add(_grid);
        }

        /// <summary>用 64 字节数组刷新表格（不触发 ValueEdited）。</summary>
        public void LoadValues(byte[] data)
        {
            if (data == null || data.Length < 64)
            {
                return;
            }
            _loading = true;
            for (int index = 0; index < 64; index++)
            {
                _values[index] = data[index];
                _grid.Rows[index].Cells[1].Value = data[index].ToString("X2");
            }
            _loading = false;
        }

        /// <summary>取当前表格里的值。</summary>
        public byte GetValue(int index)
        {
            if (index < 0 || index >= 64)
            {
                return 0;
            }
            return _values[index];
        }

        private void OnCellEndEdit(object sender, DataGridViewCellEventArgs e)
        {
            if (_loading || e.RowIndex < 0 || e.RowIndex >= 64 ||
                e.ColumnIndex != 1)
            {
                return;
            }
            DataGridViewCell cell = _grid.Rows[e.RowIndex].Cells[1];
            string text = (cell.Value == null) ? string.Empty : cell.Value.ToString().Trim();
            if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                text = text.Substring(2);
            }
            byte value;
            if (text.Length == 0 || text.Length > 2 ||
                !byte.TryParse(text, NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out value))
            {
                cell.Value = _values[e.RowIndex].ToString("X2");
                return;
            }
            cell.Value = value.ToString("X2");
            if (_values[e.RowIndex] == value)
            {
                return;
            }
            _values[e.RowIndex] = value;
            Action<int, byte> handler = ValueEdited;
            if (handler != null)
            {
                handler(e.RowIndex, value);
            }
        }
    }
}
