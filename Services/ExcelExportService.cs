using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using ClosedXML.Excel;
using Microsoft.Win32;

namespace MyuSales.Services
{
    public static class ExcelExportService
    {
        public static void ExportDataGridToExcel(DataGrid dataGrid, string defaultFileName)
        {
            try
            {
                if (dataGrid.ItemsSource == null || dataGrid.Items.Count == 0)
                {
                    MessageBox.Show("Dışa aktarılacak veri bulunamadı.", "Uyarı", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var saveDialog = new SaveFileDialog
                {
                    Filter = "Excel Dosyaları (*.xlsx)|*.xlsx|Tüm Dosyalar (*.*)|*.*",
                    FileName = defaultFileName,
                    DefaultExt = "xlsx"
                };

                if (saveDialog.ShowDialog() == true)
                {
                    using var workbook = new XLWorkbook();
                    var worksheet = workbook.Worksheets.Add("Rapor");

                    // Başlık satırı
                    int colIndex = 1;
                    foreach (DataGridColumn column in dataGrid.Columns)
                    {
                        if (column is DataGridTextColumn textColumn)
                        {
                            worksheet.Cell(1, colIndex).Value = textColumn.Header?.ToString() ?? "";
                            worksheet.Cell(1, colIndex).Style.Font.Bold = true;
                            worksheet.Cell(1, colIndex).Style.Fill.BackgroundColor = XLColor.LightGray;
                            colIndex++;
                        }
                    }

                    // Veri satırları
                    int rowIndex = 2;
                    foreach (var item in dataGrid.ItemsSource)
                    {
                        colIndex = 1;
                        foreach (DataGridColumn column in dataGrid.Columns)
                        {
                            if (column is DataGridTextColumn textColumn)
                            {
                                var binding = textColumn.Binding as System.Windows.Data.Binding;
                                if (binding != null)
                                {
                                    var propertyPath = binding.Path?.Path ?? "";
                                    var value = GetPropertyValue(item, propertyPath);
                                    
                                    // Format string varsa uygula
                                    if (!string.IsNullOrEmpty(binding.StringFormat) && value != null)
                                    {
                                        try
                                        {
                                            if (value is double d)
                                            {
                                                worksheet.Cell(rowIndex, colIndex).Value = d;
                                                worksheet.Cell(rowIndex, colIndex).Style.NumberFormat.Format = "#,##0.00";
                                            }
                                            else if (value is int i)
                                            {
                                                worksheet.Cell(rowIndex, colIndex).Value = i;
                                                worksheet.Cell(rowIndex, colIndex).Style.NumberFormat.Format = "#,##0";
                                            }
                                            else
                                            {
                                                worksheet.Cell(rowIndex, colIndex).Value = string.Format(CultureInfo.InvariantCulture, binding.StringFormat, value);
                                            }
                                        }
                                        catch
                                        {
                                            worksheet.Cell(rowIndex, colIndex).Value = value?.ToString() ?? "";
                                        }
                                    }
                                    else
                                    {
                                        worksheet.Cell(rowIndex, colIndex).Value = value?.ToString() ?? "";
                                    }
                                }
                                colIndex++;
                            }
                        }
                        rowIndex++;
                    }

                    // Sütun genişliklerini ayarla
                    for (int i = 1; i < colIndex; i++)
                    {
                        worksheet.Column(i).AdjustToContents();
                    }

                    workbook.SaveAs(saveDialog.FileName);
                    MessageBox.Show($"Rapor başarıyla dışa aktarıldı:\n{saveDialog.FileName}", "Başarılı", MessageBoxButton.OK, MessageBoxImage.Information);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Excel'e aktarılırken hata oluştu:\n{ex.Message}", "Hata", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private static object? GetPropertyValue(object obj, string propertyPath)
        {
            if (string.IsNullOrEmpty(propertyPath)) return null;

            var parts = propertyPath.Split('.');
            object? current = obj;

            foreach (var part in parts)
            {
                if (current == null) return null;

                var type = current.GetType();
                var prop = type.GetProperty(part, BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase);
                
                if (prop != null)
                {
                    current = prop.GetValue(current);
                }
                else
                {
                    // Property bulunamadı, null döndür
                    return null;
                }
            }

            return current;
        }
    }
}
