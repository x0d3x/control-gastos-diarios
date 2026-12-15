using System;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ControlGastosDiarios.Models
{
    public static class SalesConfig
    {
        public static readonly System.Collections.Generic.List<string> SalesTypes = new()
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

        public static bool IsSalesType(string type)
        {
            return type == "Ventas" || SalesTypes.Contains(type);
        }
    }

    public class ConceptCategory
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty; // Ingreso, Egreso, Inventario
    }

    public class VehiclePlate
    {
        public int Id { get; set; }
        public string Plate { get; set; } = string.Empty;
    }

    public class TemplateConcept
    {
        public int Id { get; set; }
        public string Type { get; set; } = string.Empty;
        public string Concept { get; set; } = string.Empty;
    }

    public class Concept : ObservableObject
    {
        public int Id { get; set; }
        public int CategoryId { get; set; }
        
        private string _name = string.Empty;
        public string Name
        {
            get => _name;
            set => SetProperty(ref _name, value);
        }

        private bool _isActive = true;
        public bool IsActive
        {
            get => _isActive;
            set => SetProperty(ref _isActive, value);
        }

        // Navigation property (not in DB)
        public string CategoryName { get; set; } = string.Empty;
        public string CategoryType { get; set; } = string.Empty;
    }

    public class DailyTransaction : ObservableObject
    {
        public int Id { get; set; }
        
        private DateTime _date = DateTime.Today;
        public DateTime Date
        {
            get => _date;
            set => SetProperty(ref _date, value);
        }

        private string _type = "Ventas";
        public string Type
        {
            get => _type;
            set => SetProperty(ref _type, value);
        }

        private string _concept = string.Empty;
        public string Concept
        {
            get => _concept;
            set => SetProperty(ref _concept, value);
        }

        private double _amount;
        public double Amount
        {
            get => _amount;
            set => SetProperty(ref _amount, value);
        }

        private string? _notes;
        public string? Notes
        {
            get => _notes;
            set => SetProperty(ref _notes, value);
        }
    }

    public class MonthlyInventory : ObservableObject
    {
        public int Id { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        
        private double _valorization;
        public double Valorization
        {
            get => _valorization;
            set => SetProperty(ref _valorization, value);
        }

        private string? _notes;
        public string? Notes
        {
            get => _notes;
            set => SetProperty(ref _notes, value);
        }
    }

    public class MonthlySummary
    {
        public double TotalVentas { get; set; }
        public double TotalCompras { get; set; }
        public double TotalGastos { get; set; }
        public double InventarioInicial { get; set; }
        public double TotalIngresos => TotalVentas + InventarioInicial;
        public double TotalEgresos => TotalCompras + TotalGastos;
        public double ResultadoFinal => TotalIngresos - TotalEgresos;
    }
}
