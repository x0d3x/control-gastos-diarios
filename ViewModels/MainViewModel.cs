using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlGastosDiarios.Data;
using ControlGastosDiarios.Services;

namespace ControlGastosDiarios.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        private readonly Repository _repository;
        private readonly UpdateService _updateService;

        [ObservableProperty]
        private ObservableObject _currentViewModel;

        [ObservableProperty]
        private string _updateButtonText = "🔄 Actualizar Software";

        [ObservableProperty]
        private bool _isUpdating;

        [ObservableProperty]
        private bool _hasPendingUpdate;

        [ObservableProperty]
        private string _pendingUpdateMessage = string.Empty;

        private string? _detectedLatestVersion;

        public string CurrentVersionDisplay => $"Versión {UpdateService.GetCurrentVersionString()}";

        public MainViewModel()
        {
            _repository = new Repository();
            _updateService = new UpdateService();

            ShowDashboardCommand = new RelayCommand(() => CurrentViewModel = new DashboardViewModel());
            ShowTransactionsCommand = new RelayCommand(() => CurrentViewModel = new TransactionsViewModel());

            ShowBackupCommand = new AsyncRelayCommand(async () => {
                try
                {
                    await DbContext.BackupDatabaseAsync();
                    System.Windows.MessageBox.Show("Respaldo creado con éxito en la carpeta de la aplicación.", "Respaldo Finalizado", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                    
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo()
                    {
                        FileName = DbContext.AppDataPath,
                        UseShellExecute = true
                    });
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show("Error al crear el respaldo o abrir la carpeta: " + ex.Message, "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            });

            ExportExcelCommand = new AsyncRelayCommand(async () => {
                try
                {
                    DateTime start;
                    DateTime end;
                    string filterType = "Todos";

                    if (CurrentViewModel is TransactionsViewModel tvm)
                    {
                        start = tvm.FilterStartDate;
                        end = tvm.FilterEndDate;
                        filterType = tvm.SelectedFilterType;
                    }
                    else if (CurrentViewModel is DashboardViewModel dvm)
                    {
                        start = dvm.FilterStartDate;
                        end = dvm.FilterEndDate;
                    }
                    else
                    {
                        var today = DateTime.Today;
                        start = new DateTime(today.Year, today.Month, 1);
                        end = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
                    }

                    var transactions = await _repository.GetTransactionsAsync(start, end, filterType);
                    var summary = await _repository.GetSummaryAsync(start, end);
                    var templateConcepts = await _repository.GetTemplateConceptsAsync();
                    
                    var excel = new ExcelExportService();
                    excel.ExportReport(start, end, transactions, summary, templateConcepts, filterType);
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show("Error al exportar a Excel: " + ex.Message, "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            });

            ShowRestoreCommand = new AsyncRelayCommand(async () => {
                var openFileDialog = new Microsoft.Win32.OpenFileDialog
                {
                    Filter = "Archivos de Base de Datos (*.db)|*.db",
                    Title = "Seleccione el archivo de respaldo"
                };

                if (openFileDialog.ShowDialog() == true)
                {
                    try
                    {
                        await DbContext.RestoreDatabaseAsync(openFileDialog.FileName);
                        System.Windows.MessageBox.Show("Base de datos restaurada con éxito. La aplicación se reiniciará para aplicar los cambios.", "Éxito", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                        
                        var processPath = System.Environment.ProcessPath;
                        if (processPath != null)
                        {
                            System.Diagnostics.Process.Start(processPath);
                            System.Windows.Application.Current.Shutdown();
                        }
                    }
                    catch (Exception ex)
                    {
                        System.Windows.MessageBox.Show($"Error al restaurar: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                    }
                }
            });

            ClearDatabaseCommand = new AsyncRelayCommand(async () => {
                var result = System.Windows.MessageBox.Show("¿Está seguro de que desea limpiar todas las transacciones e inventarios registrados? Esta acción no se puede deshacer.", "Confirmar Limpieza", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
                if (result == System.Windows.MessageBoxResult.Yes)
                {
                    await _repository.ClearAllDataAsync();
                    System.Windows.MessageBox.Show("La base de datos ha sido limpiada con éxito.", "Limpieza Finalizada", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                    // Refresh view
                    if (CurrentViewModel is DashboardViewModel dash)
                    {
                        await dash.LoadDataAsync();
                    }
                    else if (CurrentViewModel is TransactionsViewModel trans)
                    {
                        await trans.LoadDataAsync();
                    }
                }
            });

            // Initialize database in background
            Task.Run(async () => {
                await DbContext.InitializeDatabaseAsync();
                System.Windows.Application.Current.Dispatcher.Invoke(() => {
                    CurrentViewModel = new DashboardViewModel();
                });
            });

            // Fallback UI initialization
            _currentViewModel = new DashboardViewModel();

            CheckUpdatesCommand = new AsyncRelayCommand(CheckAndApplyUpdatesAsync);

            // Monitoreo silencioso en segundo plano para notificar automáticamente al cliente cuando haya una nueva versión en GitHub
            _ = MonitorUpdatesInBackgroundAsync();
        }

        private async Task MonitorUpdatesInBackgroundAsync()
        {
            while (true)
            {
                try
                {
                    if (!IsUpdating)
                    {
                        var info = await _updateService.CheckForUpdatesAsync();
                        if (info.IsUpdateAvailable)
                        {
                            _detectedLatestVersion = info.LatestVersionText;
                            System.Windows.Application.Current?.Dispatcher?.Invoke(() =>
                            {
                                HasPendingUpdate = true;
                                PendingUpdateMessage = $"🔔 ¡Nueva actualización disponible (v{info.LatestVersionText})! Presione el botón para actualizar el software.";
                                if (!IsUpdating)
                                {
                                    UpdateButtonText = $"🔔 Actualizar (v{info.LatestVersionText})";
                                }
                            });
                        }
                    }
                }
                catch
                {
                    // Silencioso en segundo plano si no hay internet momentáneamente
                }

                await Task.Delay(TimeSpan.FromMinutes(15));
            }
        }

        private async Task CheckAndApplyUpdatesAsync()
        {
            if (IsUpdating) return;

            IsUpdating = true;
            UpdateButtonText = "⏳ Buscando...";

            try
            {
                var info = await _updateService.CheckForUpdatesAsync();

                if (!info.IsUpdateAvailable)
                {
                    HasPendingUpdate = false;
                    _detectedLatestVersion = null;
                    System.Windows.MessageBox.Show(
                        $"El software ya está actualizado a la última versión disponible (v{info.CurrentVersionText}).",
                        "Sin Actualizaciones Pendientes",
                        System.Windows.MessageBoxButton.OK,
                        System.Windows.MessageBoxImage.Information);
                    return;
                }

                HasPendingUpdate = true;
                _detectedLatestVersion = info.LatestVersionText;
                PendingUpdateMessage = $"🔔 ¡Nueva actualización disponible (v{info.LatestVersionText})! Presione el botón para actualizar el software.";

                string notesSection = string.IsNullOrWhiteSpace(info.ReleaseNotes)
                    ? string.Empty
                    : $"\n\nNovedades:\n{info.ReleaseNotes}";

                var confirm = System.Windows.MessageBox.Show(
                    $"¡Hay una nueva actualización disponible!\n\nVersión actual: v{info.CurrentVersionText}\nNueva versión: v{info.LatestVersionText}{notesSection}\n\n¿Desea descargar e instalar la actualización ahora?\n(Sus datos se respaldarán automáticamente y el programa se reiniciará al terminar).",
                    "Actualización Disponible",
                    System.Windows.MessageBoxButton.YesNo,
                    System.Windows.MessageBoxImage.Information);

                if (confirm != System.Windows.MessageBoxResult.Yes)
                    return;

                UpdateButtonText = "⬇️ Descargando (0%)...";
                var progress = new Progress<int>(p =>
                {
                    UpdateButtonText = $"⬇️ Descargando ({p}%)...";
                });

                await _updateService.DownloadAndApplyUpdateAsync(info, progress);
            }
            catch (System.Net.Http.HttpRequestException)
            {
                System.Windows.MessageBox.Show(
                    "No se pudo conectar con GitHub para verificar actualizaciones. Verifique su conexión a Internet e inténtelo nuevamente.",
                    "Error de Conexión",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Warning);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(
                    $"Ocurrió un error al buscar o aplicar la actualización:\n{ex.Message}",
                    "Error de Actualización",
                    System.Windows.MessageBoxButton.OK,
                    System.Windows.MessageBoxImage.Error);
            }
            finally
            {
                IsUpdating = false;
                UpdateButtonText = HasPendingUpdate && !string.IsNullOrWhiteSpace(_detectedLatestVersion)
                    ? $"🔔 Actualizar (v{_detectedLatestVersion})"
                    : "🔄 Actualizar Software";
            }
        }

        public IRelayCommand ShowDashboardCommand { get; }
        public IRelayCommand ShowTransactionsCommand { get; }
        public IAsyncRelayCommand ShowBackupCommand { get; }
        public IAsyncRelayCommand ShowRestoreCommand { get; }
        public IAsyncRelayCommand ExportExcelCommand { get; }
        public IAsyncRelayCommand ClearDatabaseCommand { get; }
        public IAsyncRelayCommand CheckUpdatesCommand { get; }
    }
}
