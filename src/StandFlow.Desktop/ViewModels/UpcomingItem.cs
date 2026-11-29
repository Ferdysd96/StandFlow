using System.Windows.Media;

using Wpf.Ui.Controls;

namespace StandFlow.Desktop.ViewModels;

/// <summary>Fila de "Próximas actividades" del dashboard. <paramref name="IsLast"/> corta la línea que une las filas.</summary>
public sealed record UpcomingItem(string Name, string DurationText, SymbolRegular Symbol, Brush Brush, bool IsLast);
