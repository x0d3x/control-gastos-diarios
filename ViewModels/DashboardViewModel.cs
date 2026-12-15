using System;
using System.Collections.ObjectModel;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlGastosDiarios.Data;
using ControlGastosDiarios.Models;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using System.Linq;
using System.Collections.Generic;

namespace ControlGastosDiarios.ViewModels
{
    public partial class DashboardViewModel : ObservableObject
    {
        private readonly Repository _repository;

        [ObservableProperty]
        private DateTime _filterStartDate;

        [ObservableProperty]
        private DateTime _filterEndDate;

        [ObservableProperty]
        private double _totalVentas;

        [ObservableProperty]
        private double _totalCompras;

        [ObservableProperty]
        private double _totalGastos;

        [ObservableProperty]
        private double _totalEgresos;

        [ObservableProperty]
        private double _inventarioInicial;

        [ObservableProperty]
        private double _resultadoNeto;

        [ObservableProperty]
        private bool _isLoading;

        [ObservableProperty]
        private ISeries[] _seriesEgresos = Array.Empty<ISeries>();

        [ObservableProperty]
        private ISeries[] _seriesIngresos = Array.Empty<ISeries>();

        public ObservableCollection<DailyTransaction> Transactions { get; } = new();

        public DashboardViewModel()
        {
            _repository = new Repository();

            var today = DateTime.Today;
            FilterStartDate = new DateTime(today.Year, today.Month, 1);
            FilterEndDate = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));

            LoadDataCommand = new AsyncRelayCommand(LoadDataAsync);
            SaveInventarioCommand = new AsyncRelayCommand(SaveInventarioAsync);

            // Load data when selections change
            PropertyChanged += (s, e) =>
            {
                if (e.PropertyName == nameof(FilterStartDate) || e.PropertyName == nameof(FilterEndDate))
                {
                    LoadDataCommand.Execute(null);
                }
            };

            LoadDataCommand.Execute(null);
        }

        public IAsyncRelayCommand LoadDataCommand { get; }
        public IAsyncRelayCommand SaveInventarioCommand { get; }

        public async Task SaveInventarioAsync()
        {
            var inventory = new MonthlyInventory
            {
                Year = FilterStartDate.Year,
                Month = FilterStartDate.Month,
                Valorization = InventarioInicial,
                Notes = "Inventario inicial mes anterior"
            };
            await _repository.SaveMonthlyInventoryAsync(inventory);
            await LoadDataAsync();
        }

        public async Task LoadDataAsync()
        {
            IsLoading = true;
            try
            {
                var summary = await _repository.GetSummaryAsync(FilterStartDate, FilterEndDate);
                TotalVentas = summary.TotalVentas;
                TotalCompras = summary.TotalCompras;
                TotalGastos = summary.TotalGastos;
                InventarioInicial = summary.InventarioInicial;
                TotalEgresos = summary.TotalEgresos;
                ResultadoNeto = summary.ResultadoFinal;

                var transList = await _repository.GetTransactionsAsync(FilterStartDate, FilterEndDate);
                Transactions.Clear();
                foreach (var t in transList)
                {
                    Transactions.Add(t);
                }

                var groupedEgresos = transList
                    .Where(t => !SalesConfig.IsSalesType(t.Type)) // Asumimos que todo lo demás es egreso
                    .GroupBy(t => t.Type)
                    .Where(g => g.Sum(x => x.Amount) > 0)
                    .Select(g => new PieSeries<double>
                    {
                        Values = new double[] { g.Sum(x => x.Amount) },
                        Name = g.Key
                    })
                    .ToArray();

                SeriesEgresos = groupedEgresos;

                // Generar series para el Gráfico de Ingresos
                var groupedIngresos = new List<ISeries>();
                if (summary.TotalVentas > 0)
                {
                    groupedIngresos.Add(new PieSeries<double>
                    {
                        Values = new double[] { summary.TotalVentas },
                        Name = "Ventas"
                    });
                }
                if (summary.InventarioInicial > 0)
                {
                    groupedIngresos.Add(new PieSeries<double>
                    {
                        Values = new double[] { summary.InventarioInicial },
                        Name = "Inventario Inicial"
                    });
                }
                SeriesIngresos = groupedIngresos.ToArray();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error loading dashboard: {ex.Message}");
            }
            finally
            {
                IsLoading = false;
            }
        }
    }
}
