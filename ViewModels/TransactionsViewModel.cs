using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ControlGastosDiarios.Data;
using ControlGastosDiarios.Models;

namespace ControlGastosDiarios.ViewModels
{
    public partial class TransactionsViewModel : ObservableObject
    {
        private readonly Repository _repository;

        [ObservableProperty]
        private DateTime _filterStartDate;

        [ObservableProperty]
        private DateTime _filterEndDate;

        [ObservableProperty]
        private DailyTransaction? _selectedTransaction;

        [ObservableProperty]
        private string _selectedFilterType = "Todos";

        // Form Fields
        [ObservableProperty]
        private DateTime _newDate = DateTime.Today;

        [ObservableProperty]
        private string _newType = "Ventas";

        [ObservableProperty]
        private string _newConceptText = string.Empty;

        [ObservableProperty]
        private double _newAmount;

        [ObservableProperty]
        private string? _newNotes;

        [ObservableProperty]
        private bool _isEditing;

        [ObservableProperty]
        private string _newSalesType = "VENTA C7";

        [ObservableProperty]
        private string _newIvaSubtype = "Transporte San Sebastian";

        [ObservableProperty]
        private string _newRemuneracionesSubtype = "Administrativo";

        [ObservableProperty]
        private string _newCotizacionesSubtype = "Transporte San Sebastian";

        [ObservableProperty]
        private string? _selectedVehiclePlate;

        [ObservableProperty]
        private string _newVehiclePlateInput = string.Empty;

        [ObservableProperty]
        private string _newBencinaExpenseType = "Combustible";

        public ObservableCollection<DailyTransaction> Transactions { get; } = new();
        
        public ObservableCollection<string> FilterTypes { get; } = new() { "Todos", "Ventas", "Costos/compras", "IVA", "Gastos generales", "Remuneraciones", "Gastos extra", "Cotizaciones", "Bencina" };
        public ObservableCollection<string> Types { get; } = new() { "Ventas", "Costos/compras", "IVA", "Gastos generales", "Remuneraciones", "Gastos extra", "Cotizaciones", "Bencina" };

        public bool IsVentasSelected => NewType == "Ventas";
        public bool IsIvaSelected => NewType == "IVA";
        public bool IsRemuneracionesSelected => NewType == "Remuneraciones";
        public bool IsCotizacionesSelected => NewType == "Cotizaciones";
        public bool IsBencinaSelected => NewType == "Bencina";
        public bool HasNoVehiclePlates => VehiclePlates.Count == 0;
        public string ConceptLabel => IsBencinaSelected ? "Detalle / Concepto (opcional)" : "Concepto";

        public ObservableCollection<string> IvaSubtypes { get; } = new() { "Transporte San Sebastian", "Fabrica" };
        public ObservableCollection<string> RemuneracionesSubtypes { get; } = new() { "Administrativo", "Despacho", "Aseo", "Panificador", "Chofer", "Envasacor", "Cajera" };
        public ObservableCollection<string> CotizacionesSubtypes { get; } = new() { "Transporte San Sebastian", "Fabrica" };
        public ObservableCollection<string> VehiclePlates { get; } = new();
        public ObservableCollection<string> BencinaExpenseTypes { get; } = new() { "Combustible", "Reparación", "Arriendo Camioneta" };
        public ObservableCollection<string> CurrentTypeConcepts { get; } = new();

        private System.Collections.Generic.List<TemplateConcept> _allTemplateConcepts = new();

        private readonly System.Collections.Generic.List<string> _defaultSalesTypes = new()
        {
            "VENTA C7",
            "VENTA C SUR",
            "VENTA V ALEMANA",
            "EDUARDO RTO CC1",
            "JULIO RTO CC2",
            "ESTAY RTO",
            "MORALES RTO",
            "CLIENTES CREDITO",
            "FABRICA GUIAS",
            "FABRICA BOLETAS",
            "VTA NEGRA"
        };

        public ObservableCollection<string> SalesTypes { get; }

        partial void OnNewTypeChanged(string value)
        {
            OnPropertyChanged(nameof(IsVentasSelected));
            OnPropertyChanged(nameof(IsIvaSelected));
            OnPropertyChanged(nameof(IsRemuneracionesSelected));
            OnPropertyChanged(nameof(IsCotizacionesSelected));
            OnPropertyChanged(nameof(IsBencinaSelected));
            OnPropertyChanged(nameof(ConceptLabel));
            RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: true);
        }

        partial void OnNewSalesTypeChanged(string value) => RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: true);
        partial void OnNewIvaSubtypeChanged(string value) => RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: true);
        partial void OnNewRemuneracionesSubtypeChanged(string value) => RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: true);
        partial void OnNewCotizacionesSubtypeChanged(string value) => RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: true);
        partial void OnSelectedVehiclePlateChanged(string? value) => RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: false);

        private string GetCurrentEffectiveType()
        {
            if (NewType == "Ventas") return NewSalesType;
            if (NewType == "IVA") return $"IVA - {NewIvaSubtype}";
            if (NewType == "Remuneraciones") return $"Remuneraciones - {NewRemuneracionesSubtype}";
            if (NewType == "Cotizaciones") return $"Cotizaciones - {NewCotizacionesSubtype}";
            if (NewType == "Bencina")
            {
                return !string.IsNullOrWhiteSpace(SelectedVehiclePlate)
                    ? $"Bencina - {SelectedVehiclePlate.Trim().ToUpperInvariant()}"
                    : "Bencina";
            }
            return NewType;
        }

        private void RefreshCurrentTypeConcepts(bool autoSelectWhenNotEditing)
        {
            string preservedText = NewConceptText;
            string effectiveType = GetCurrentEffectiveType();

            var matching = _allTemplateConcepts
                .Where(t => t.Type.Equals(effectiveType, StringComparison.OrdinalIgnoreCase))
                .Select(t => t.Concept)
                .Where(c => !IsBencinaSelected || (
                    !c.Equals("Combustible", StringComparison.OrdinalIgnoreCase) &&
                    !c.Equals("Reparación", StringComparison.OrdinalIgnoreCase) &&
                    !c.Equals("Arriendo Camioneta", StringComparison.OrdinalIgnoreCase)))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(c => c)
                .ToList();

            CurrentTypeConcepts.Clear();
            foreach (var c in matching)
            {
                CurrentTypeConcepts.Add(c);
            }

            if (IsEditing)
            {
                NewConceptText = preservedText;
            }
            else if (autoSelectWhenNotEditing)
            {
                if (!IsBencinaSelected && CurrentTypeConcepts.Count == 1)
                {
                    NewConceptText = CurrentTypeConcepts[0];
                }
                else
                {
                    NewConceptText = string.Empty;
                }
            }
            else
            {
                NewConceptText = preservedText;
            }
        }

        public TransactionsViewModel()
        {
            _repository = new Repository();
            SalesTypes = new ObservableCollection<string>(_defaultSalesTypes);

            // Default filters to current month
            var today = DateTime.Today;
            FilterStartDate = new DateTime(today.Year, today.Month, 1);
            FilterEndDate = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));

            LoadDataCommand = new AsyncRelayCommand(LoadDataAsync);
            SaveTransactionCommand = new AsyncRelayCommand(SaveTransactionAsync);
            DeleteTransactionCommand = new AsyncRelayCommand(DeleteTransactionAsync);
            StartEditCommand = new RelayCommand(StartEdit);
            CancelEditCommand = new RelayCommand(CancelEdit);
            AddVehiclePlateCommand = new AsyncRelayCommand(AddVehiclePlateAsync);
            DeleteVehiclePlateCommand = new AsyncRelayCommand(DeleteVehiclePlateAsync);
            AddTemplateConceptCommand = new AsyncRelayCommand(AddTemplateConceptAsync);
            RemoveTemplateConceptCommand = new AsyncRelayCommand(RemoveTemplateConceptAsync);

            LoadDataCommand.Execute(null);
        }

        public IAsyncRelayCommand LoadDataCommand { get; }
        public IAsyncRelayCommand SaveTransactionCommand { get; }
        public IAsyncRelayCommand DeleteTransactionCommand { get; }
        public IRelayCommand StartEditCommand { get; }
        public IRelayCommand CancelEditCommand { get; }
        public IAsyncRelayCommand AddVehiclePlateCommand { get; }
        public IAsyncRelayCommand DeleteVehiclePlateCommand { get; }
        public IAsyncRelayCommand AddTemplateConceptCommand { get; }
        public IAsyncRelayCommand RemoveTemplateConceptCommand { get; }

        public async Task LoadTemplateConceptsAsync(bool autoSelectIfEmpty = false)
        {
            _allTemplateConcepts = (await _repository.GetTemplateConceptsAsync()).ToList();
            bool shouldAutoSelect = autoSelectIfEmpty && !IsEditing && string.IsNullOrWhiteSpace(NewConceptText);
            RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: shouldAutoSelect);
        }

        private string ResolveBencinaConcept()
        {
            string savedConcept = NewConceptText?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(savedConcept) || savedConcept.Equals(NewBencinaExpenseType, StringComparison.OrdinalIgnoreCase))
            {
                return NewBencinaExpenseType;
            }
            if (savedConcept.Equals("Combustible", StringComparison.OrdinalIgnoreCase) ||
                savedConcept.Equals("Reparación", StringComparison.OrdinalIgnoreCase) ||
                savedConcept.Equals("Arriendo Camioneta", StringComparison.OrdinalIgnoreCase) ||
                savedConcept.StartsWith("Combustible - ", StringComparison.OrdinalIgnoreCase) ||
                savedConcept.StartsWith("Reparación - ", StringComparison.OrdinalIgnoreCase) ||
                savedConcept.StartsWith("Arriendo Camioneta - ", StringComparison.OrdinalIgnoreCase))
            {
                return savedConcept;
            }
            return $"{NewBencinaExpenseType} - {savedConcept}";
        }

        private async Task AddTemplateConceptAsync()
        {
            if (NewType == "Bencina" && string.IsNullOrWhiteSpace(SelectedVehiclePlate))
            {
                System.Windows.MessageBox.Show("Seleccione primero una patente de camioneta.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            string effectiveType = GetCurrentEffectiveType();
            string conceptToPin = NewType == "Bencina" ? ResolveBencinaConcept() : (NewConceptText?.Trim() ?? string.Empty);

            if (string.IsNullOrWhiteSpace(conceptToPin))
            {
                System.Windows.MessageBox.Show("Escriba o seleccione un concepto para fijarlo en la plantilla de Excel.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            try
            {
                await _repository.AddTemplateConceptAsync(effectiveType, conceptToPin);
                string keepText = NewConceptText;
                await LoadTemplateConceptsAsync();
                NewConceptText = keepText;
                System.Windows.MessageBox.Show($"'{conceptToPin}' quedó fijado en '{effectiveType}' para aparecer siempre en el Excel (aunque aún esté en blanco).", "Plantilla Actualizada", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error al fijar concepto: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private async Task RemoveTemplateConceptAsync()
        {
            if (NewType == "Bencina" && string.IsNullOrWhiteSpace(SelectedVehiclePlate))
            {
                System.Windows.MessageBox.Show("Seleccione primero una patente de camioneta.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            string effectiveType = GetCurrentEffectiveType();
            string conceptToUnpin = NewType == "Bencina" ? ResolveBencinaConcept() : (NewConceptText?.Trim() ?? string.Empty);

            if (string.IsNullOrWhiteSpace(conceptToUnpin))
            {
                System.Windows.MessageBox.Show("Seleccione de la lista el concepto fijo que desea quitar de la plantilla de Excel.", "Aviso", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }

            bool exists = _allTemplateConcepts.Any(t =>
                t.Type.Equals(effectiveType, StringComparison.OrdinalIgnoreCase) &&
                t.Concept.Equals(conceptToUnpin, StringComparison.OrdinalIgnoreCase));

            if (!exists)
            {
                System.Windows.MessageBox.Show($"El concepto '{conceptToUnpin}' no se encuentra en la plantilla fija de '{effectiveType}'.", "Aviso", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }

            var confirm = System.Windows.MessageBox.Show(
                $"¿Desea quitar '{conceptToUnpin}' de los ítems fijos de '{effectiveType}'?\n(Ya no aparecerá en blanco en el Excel si no tiene movimientos en el mes).",
                "Quitar de Plantilla Excel",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question);

            if (confirm != System.Windows.MessageBoxResult.Yes) return;

            try
            {
                await _repository.DeleteTemplateConceptAsync(effectiveType, conceptToUnpin);
                NewConceptText = string.Empty;
                await LoadTemplateConceptsAsync();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error al quitar concepto fijo: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        public async Task LoadVehiclePlatesAsync()
        {
            var previousSelection = SelectedVehiclePlate;
            var plates = (await _repository.GetVehiclePlatesAsync()).ToList();

            VehiclePlates.Clear();
            foreach (var p in plates)
            {
                VehiclePlates.Add(p);
            }

            if (!string.IsNullOrWhiteSpace(previousSelection) && VehiclePlates.Contains(previousSelection))
            {
                SelectedVehiclePlate = previousSelection;
            }
            else
            {
                SelectedVehiclePlate = VehiclePlates.FirstOrDefault();
            }

            OnPropertyChanged(nameof(HasNoVehiclePlates));
        }

        private async Task AddVehiclePlateAsync()
        {
            string plate = NewVehiclePlateInput?.Trim().ToUpperInvariant() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(plate))
            {
                System.Windows.MessageBox.Show("Por favor, escriba una patente para agregar (ejemplo: ABCD-12).", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            try
            {
                await _repository.AddVehiclePlateAsync(plate);
                NewVehiclePlateInput = string.Empty;
                await LoadVehiclePlatesAsync();
                await LoadTemplateConceptsAsync();
                SelectedVehiclePlate = VehiclePlates.FirstOrDefault(p => p.Equals(plate, StringComparison.OrdinalIgnoreCase)) ?? plate;
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error al guardar la patente: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private async Task DeleteVehiclePlateAsync()
        {
            if (string.IsNullOrWhiteSpace(SelectedVehiclePlate))
            {
                System.Windows.MessageBox.Show("Seleccione una patente de la lista para eliminar.", "Aviso", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                return;
            }

            string plateToDelete = SelectedVehiclePlate;
            var confirm = System.Windows.MessageBox.Show(
                $"¿Desea eliminar la patente '{plateToDelete}' de la lista?\n(Los registros históricos ya guardados con esta patente no se borrarán).",
                "Confirmar Eliminación de Patente",
                System.Windows.MessageBoxButton.YesNo,
                System.Windows.MessageBoxImage.Question);

            if (confirm != System.Windows.MessageBoxResult.Yes) return;

            try
            {
                await _repository.DeleteVehiclePlateAsync(plateToDelete);
                SelectedVehiclePlate = null;
                await LoadVehiclePlatesAsync();
                await LoadTemplateConceptsAsync();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error al eliminar la patente: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        public async Task LoadDataAsync()
        {
            try
            {
                await LoadVehiclePlatesAsync();
                await LoadTemplateConceptsAsync(autoSelectIfEmpty: true);

                // Load transactions
                var transList = await _repository.GetTransactionsAsync(FilterStartDate, FilterEndDate, SelectedFilterType);
                Transactions.Clear();
                foreach (var t in transList)
                {
                    Transactions.Add(t);
                }
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error al cargar los datos: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private async Task SaveTransactionAsync()
        {
            if (NewType != "Bencina" && string.IsNullOrWhiteSpace(NewConceptText))
            {
                System.Windows.MessageBox.Show("Por favor, ingrese un concepto.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            if (NewType == "Ventas" && string.IsNullOrWhiteSpace(NewSalesType))
            {
                System.Windows.MessageBox.Show("Por favor, seleccione un subtipo de venta.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            if (NewType == "IVA" && string.IsNullOrWhiteSpace(NewIvaSubtype))
            {
                System.Windows.MessageBox.Show("Por favor, seleccione un subtipo de IVA.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            if (NewType == "Remuneraciones" && string.IsNullOrWhiteSpace(NewRemuneracionesSubtype))
            {
                System.Windows.MessageBox.Show("Por favor, seleccione un subtipo de remuneración.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            if (NewType == "Cotizaciones" && string.IsNullOrWhiteSpace(NewCotizacionesSubtype))
            {
                System.Windows.MessageBox.Show("Por favor, seleccione un subtipo de cotización.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            if (NewType == "Bencina")
            {
                if (string.IsNullOrWhiteSpace(SelectedVehiclePlate) && !string.IsNullOrWhiteSpace(NewVehiclePlateInput))
                {
                    await AddVehiclePlateAsync();
                }

                if (string.IsNullOrWhiteSpace(SelectedVehiclePlate))
                {
                    System.Windows.MessageBox.Show("Por favor, seleccione o agregue una patente de camioneta.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }

                if (string.IsNullOrWhiteSpace(NewBencinaExpenseType))
                {
                    System.Windows.MessageBox.Show("Por favor, seleccione el tipo de gasto (Combustible o Reparación).", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                    return;
                }
            }

            if (NewAmount == 0)
            {
                System.Windows.MessageBox.Show("El monto no puede ser cero.", "Validación", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
                return;
            }

            try
            {
                string savedType = NewType;
                if (NewType == "Ventas") savedType = NewSalesType;
                else if (NewType == "IVA") savedType = $"IVA - {NewIvaSubtype}";
                else if (NewType == "Remuneraciones") savedType = $"Remuneraciones - {NewRemuneracionesSubtype}";
                else if (NewType == "Cotizaciones") savedType = $"Cotizaciones - {NewCotizacionesSubtype}";
                else if (NewType == "Bencina") savedType = $"Bencina - {SelectedVehiclePlate!.Trim().ToUpperInvariant()}";

                string savedConcept = NewType == "Bencina"
                    ? ResolveBencinaConcept()
                    : (NewConceptText?.Trim() ?? string.Empty);

                if (IsEditing && SelectedTransaction != null)
                {
                    SelectedTransaction.Date = NewDate;
                    SelectedTransaction.Type = savedType;
                    SelectedTransaction.Concept = savedConcept;
                    SelectedTransaction.Amount = NewAmount;
                    SelectedTransaction.Notes = NewNotes;

                    await _repository.UpdateTransactionAsync(SelectedTransaction);
                    System.Windows.MessageBox.Show("Transacción actualizada con éxito.", "Éxito", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                }
                else
                {
                    var transaction = new DailyTransaction
                    {
                        Date = NewDate,
                        Type = savedType,
                        Concept = savedConcept,
                        Amount = NewAmount,
                        Notes = NewNotes
                    };

                    await _repository.AddTransactionAsync(transaction);
                    System.Windows.MessageBox.Show("Transacción registrada con éxito.", "Éxito", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
                }

                ResetForm();
                await LoadDataAsync();
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show($"Error al guardar: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
            }
        }

        private async Task DeleteTransactionAsync()
        {
            if (SelectedTransaction == null) return;

            var result = System.Windows.MessageBox.Show("¿Está seguro de que desea eliminar esta transacción?", "Confirmar Eliminación", System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Question);
            if (result == System.Windows.MessageBoxResult.Yes)
            {
                try
                {
                    await _repository.DeleteTransactionAsync(SelectedTransaction.Id);
                    await LoadDataAsync();
                }
                catch (Exception ex)
                {
                    System.Windows.MessageBox.Show($"Error al eliminar: {ex.Message}", "Error", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Error);
                }
            }
        }

        private void StartEdit()
        {
            if (SelectedTransaction == null) return;

            IsEditing = true;
            NewDate = SelectedTransaction.Date;
            NewConceptText = SelectedTransaction.Concept;
            NewAmount = SelectedTransaction.Amount;
            NewNotes = SelectedTransaction.Notes;

            if (SalesConfig.IsSalesType(SelectedTransaction.Type))
            {
                NewType = "Ventas";
                if (!SalesTypes.Contains(SelectedTransaction.Type))
                {
                    SalesTypes.Add(SelectedTransaction.Type);
                }
                NewSalesType = SelectedTransaction.Type;
            }
            else if (SelectedTransaction.Type.StartsWith("IVA - "))
            {
                NewType = "IVA";
                var sub = SelectedTransaction.Type.Substring(6);
                if (!IvaSubtypes.Contains(sub))
                {
                    IvaSubtypes.Add(sub);
                }
                NewIvaSubtype = sub;
            }
            else if (SelectedTransaction.Type == "IVA")
            {
                NewType = "IVA";
                NewIvaSubtype = "Transporte San Sebastian";
            }
            else if (SelectedTransaction.Type.StartsWith("Remuneraciones - "))
            {
                NewType = "Remuneraciones";
                var sub = SelectedTransaction.Type.Substring(17);
                if (!RemuneracionesSubtypes.Contains(sub))
                {
                    RemuneracionesSubtypes.Add(sub);
                }
                NewRemuneracionesSubtype = sub;
            }
            else if (SelectedTransaction.Type == "Remuneraciones")
            {
                NewType = "Remuneraciones";
                NewRemuneracionesSubtype = "Administrativo";
            }
            else if (SelectedTransaction.Type.StartsWith("Cotizaciones - "))
            {
                NewType = "Cotizaciones";
                var sub = SelectedTransaction.Type.Substring(15);
                if (!CotizacionesSubtypes.Contains(sub))
                {
                    CotizacionesSubtypes.Add(sub);
                }
                NewCotizacionesSubtype = sub;
            }
            else if (SelectedTransaction.Type == "Cotizaciones")
            {
                NewType = "Cotizaciones";
                NewCotizacionesSubtype = "Transporte San Sebastian";
            }
            else if (SelectedTransaction.Type.StartsWith("Bencina - ", StringComparison.OrdinalIgnoreCase) || SelectedTransaction.Type.Equals("Bencina", StringComparison.OrdinalIgnoreCase))
            {
                NewType = "Bencina";
                if (SelectedTransaction.Type.StartsWith("Bencina - ", StringComparison.OrdinalIgnoreCase))
                {
                    var plate = SelectedTransaction.Type.Substring(10).Trim().ToUpperInvariant();
                    if (!string.IsNullOrWhiteSpace(plate) && !VehiclePlates.Contains(plate))
                    {
                        VehiclePlates.Add(plate);
                        OnPropertyChanged(nameof(HasNoVehiclePlates));
                    }
                    SelectedVehiclePlate = plate;
                }

                string concept = SelectedTransaction.Concept?.Trim() ?? string.Empty;
                if (concept.Equals("Arriendo Camioneta", StringComparison.OrdinalIgnoreCase))
                {
                    NewBencinaExpenseType = "Arriendo Camioneta";
                    NewConceptText = string.Empty;
                }
                else if (concept.StartsWith("Arriendo Camioneta - ", StringComparison.OrdinalIgnoreCase))
                {
                    NewBencinaExpenseType = "Arriendo Camioneta";
                    NewConceptText = concept.Substring(21).Trim();
                }
                else if (concept.Equals("Reparación", StringComparison.OrdinalIgnoreCase) || concept.Equals("Reparacion", StringComparison.OrdinalIgnoreCase))
                {
                    NewBencinaExpenseType = "Reparación";
                    NewConceptText = string.Empty;
                }
                else if (concept.StartsWith("Reparación - ", StringComparison.OrdinalIgnoreCase) || concept.StartsWith("Reparacion - ", StringComparison.OrdinalIgnoreCase))
                {
                    NewBencinaExpenseType = "Reparación";
                    NewConceptText = concept.Substring(13).Trim();
                }
                else if (concept.Equals("Combustible", StringComparison.OrdinalIgnoreCase))
                {
                    NewBencinaExpenseType = "Combustible";
                    NewConceptText = string.Empty;
                }
                else if (concept.StartsWith("Combustible - ", StringComparison.OrdinalIgnoreCase))
                {
                    NewBencinaExpenseType = "Combustible";
                    NewConceptText = concept.Substring(14).Trim();
                }
                else
                {
                    NewBencinaExpenseType = "Combustible";
                    NewConceptText = concept;
                }
            }
            else
            {
                NewType = SelectedTransaction.Type;
            }
        }

        private void CancelEdit()
        {
            ResetForm();
        }

        private void ResetForm()
        {
            NewDate = DateTime.Today;
            NewType = "Ventas";
            NewSalesType = "VENTA C7";
            NewIvaSubtype = "Transporte San Sebastian";
            NewRemuneracionesSubtype = "Administrativo";
            NewCotizacionesSubtype = "Transporte San Sebastian";
            NewBencinaExpenseType = "Combustible";
            NewVehiclePlateInput = string.Empty;

            SalesTypes.Clear();
            foreach (var t in _defaultSalesTypes)
            {
                SalesTypes.Add(t);
            }

            IvaSubtypes.Clear();
            IvaSubtypes.Add("Transporte San Sebastian");
            IvaSubtypes.Add("Fabrica");

            RemuneracionesSubtypes.Clear();
            RemuneracionesSubtypes.Add("Administrativo");
            RemuneracionesSubtypes.Add("Despacho");
            RemuneracionesSubtypes.Add("Aseo");
            RemuneracionesSubtypes.Add("Panificador");
            RemuneracionesSubtypes.Add("Chofer");
            RemuneracionesSubtypes.Add("Envasacor");
            RemuneracionesSubtypes.Add("Cajera");

            CotizacionesSubtypes.Clear();
            CotizacionesSubtypes.Add("Transporte San Sebastian");
            CotizacionesSubtypes.Add("Fabrica");

            NewConceptText = string.Empty;
            NewAmount = 0;
            NewNotes = string.Empty;
            IsEditing = false;
            SelectedTransaction = null;
            RefreshCurrentTypeConcepts(autoSelectWhenNotEditing: true);
        }
    }
}
