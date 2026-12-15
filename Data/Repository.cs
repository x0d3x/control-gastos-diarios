using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Dapper;
using ControlGastosDiarios.Models;

namespace ControlGastosDiarios.Data
{
    public class Repository
    {
        public async Task<IEnumerable<Concept>> GetConceptsAsync(bool onlyActive = false)
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                SELECT c.Id, c.CategoryId, c.Name, c.IsActive, cat.Name AS CategoryName, cat.Type AS CategoryType
                FROM Concepts c
                INNER JOIN ConceptCategories cat ON c.CategoryId = cat.Id
                WHERE 1=1";
            
            if (onlyActive)
            {
                sql += " AND c.IsActive = 1";
            }

            sql += " ORDER BY cat.Id, c.Name";
            return await connection.QueryAsync<Concept>(sql);
        }

        public async Task<int> AddConceptAsync(Concept concept)
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                INSERT INTO Concepts (CategoryId, Name, IsActive)
                VALUES (@CategoryId, @Name, @IsActive);
                SELECT last_insert_rowid();";
            return await connection.ExecuteScalarAsync<int>(sql, concept);
        }

        public async Task UpdateConceptAsync(Concept concept)
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                UPDATE Concepts 
                SET CategoryId = @CategoryId, Name = @Name, IsActive = @IsActive
                WHERE Id = @Id";
            await connection.ExecuteAsync(sql, concept);
        }

        public async Task<IEnumerable<DailyTransaction>> GetTransactionsAsync(DateTime start, DateTime end, string filterType = "Todos")
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                SELECT Id, Date, Type, Concept, Amount, Notes
                FROM DailyTransactions
                WHERE Date >= @Start AND Date <= @End";
                
            if (filterType != "Todos")
            {
                if (filterType == "Ventas")
                {
                    sql += " AND (Type = 'Ventas' OR Type IN ('VENTA C7', 'VENTA C SUR', 'VENTA V ALEMANA', 'EDUARDO RTO CC1', 'JULIO RTO CC2', 'ESTAY RTO', 'MORALES RTO', 'CLIENTES CREDITO', 'FABRICA GUIAS', 'FABRICA BOLETAS', 'VTA NEGRA'))";
                }
                else if (filterType == "Remuneraciones")
                {
                    sql += " AND (Type = 'Remuneraciones' OR Type LIKE 'Remuneraciones - %')";
                }
                else if (filterType == "IVA")
                {
                    sql += " AND (Type = 'IVA' OR Type LIKE 'IVA - %')";
                }
                else if (filterType == "Cotizaciones")
                {
                    sql += " AND (Type = 'Cotizaciones' OR Type LIKE 'Cotizaciones - %')";
                }
                else if (filterType == "Bencina")
                {
                    sql += " AND (Type = 'Bencina' OR Type LIKE 'Bencina - %')";
                }
                else
                {
                    sql += " AND Type = @Type";
                }
            }
            
            sql += " ORDER BY Date DESC, Id DESC";
            
            var result = await connection.QueryAsync<dynamic>(sql, new { Start = start.ToString("yyyy-MM-dd"), End = end.ToString("yyyy-MM-dd"), Type = filterType });
            
            var transactions = new List<DailyTransaction>();
            foreach (var r in result)
            {
                transactions.Add(new DailyTransaction
                {
                    Id = (int)r.Id,
                    Date = DateTime.Parse(r.Date),
                    Type = r.Type,
                    Concept = r.Concept,
                    Amount = (double)r.Amount,
                    Notes = r.Notes
                });
            }
            return transactions;
        }

        public async Task<int> AddTransactionAsync(DailyTransaction transaction)
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                INSERT INTO DailyTransactions (Date, Type, Concept, Amount, Notes)
                VALUES (@Date, @Type, @Concept, @Amount, @Notes);
                SELECT last_insert_rowid();";
            return await connection.ExecuteScalarAsync<int>(sql, new {
                Date = transaction.Date.ToString("yyyy-MM-dd"),
                transaction.Type,
                transaction.Concept,
                transaction.Amount,
                transaction.Notes
            });
        }

        public async Task UpdateTransactionAsync(DailyTransaction transaction)
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                UPDATE DailyTransactions
                SET Date = @Date, Type = @Type, Concept = @Concept, Amount = @Amount, Notes = @Notes
                WHERE Id = @Id";
            await connection.ExecuteAsync(sql, new {
                Date = transaction.Date.ToString("yyyy-MM-dd"),
                transaction.Type,
                transaction.Concept,
                transaction.Amount,
                transaction.Notes,
                transaction.Id
            });
        }

        public async Task DeleteTransactionAsync(int id)
        {
            using var connection = DbContext.GetConnection();
            string sql = "DELETE FROM DailyTransactions WHERE Id = @Id";
            await connection.ExecuteAsync(sql, new { Id = id });
        }

        public async Task<MonthlyInventory?> GetMonthlyInventoryAsync(int year, int month)
        {
            using var connection = DbContext.GetConnection();
            string sql = "SELECT * FROM MonthlyInventories WHERE Year = @Year AND Month = @Month";
            return await connection.QueryFirstOrDefaultAsync<MonthlyInventory>(sql, new { Year = year, Month = month });
        }

        public async Task SaveMonthlyInventoryAsync(MonthlyInventory inventory)
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                INSERT INTO MonthlyInventories (Year, Month, Valorization, Notes)
                VALUES (@Year, @Month, @Valorization, @Notes)
                ON CONFLICT(Year, Month) DO UPDATE SET
                    Valorization = excluded.Valorization,
                    Notes = excluded.Notes";
            await connection.ExecuteAsync(sql, inventory);
        }

        public async Task<MonthlySummary> GetMonthlySummaryAsync(int year, int month)
        {
            using var connection = DbContext.GetConnection();
            var startOfMonth = new DateTime(year, month, 1).ToString("yyyy-MM-dd");
            var endOfMonth = new DateTime(year, month, DateTime.DaysInMonth(year, month)).ToString("yyyy-MM-dd");

            string salesSql = "SELECT SUM(Amount) FROM DailyTransactions WHERE (Type = 'Ventas' OR Type IN ('VENTA C7', 'VENTA C SUR', 'VENTA V ALEMANA', 'EDUARDO RTO CC1', 'JULIO RTO CC2', 'ESTAY RTO', 'MORALES RTO', 'CLIENTES CREDITO', 'FABRICA GUIAS', 'FABRICA BOLETAS', 'VTA NEGRA')) AND Date >= @Start AND Date <= @End";
            double totalVentas = await connection.ExecuteScalarAsync<double?>(salesSql, new { Start = startOfMonth, End = endOfMonth }) ?? 0;

            string purchasesSql = "SELECT SUM(Amount) FROM DailyTransactions WHERE Type = 'Costos/compras' AND Date >= @Start AND Date <= @End";
            double totalCompras = await connection.ExecuteScalarAsync<double?>(purchasesSql, new { Start = startOfMonth, End = endOfMonth }) ?? 0;

            string expensesSql = "SELECT SUM(Amount) FROM DailyTransactions WHERE (Type IN ('Gastos generales', 'Remuneraciones', 'Gastos extra', 'IVA', 'Cotizaciones', 'Bencina') OR Type LIKE 'Remuneraciones - %' OR Type LIKE 'IVA - %' OR Type LIKE 'Cotizaciones - %' OR Type LIKE 'Bencina - %') AND Date >= @Start AND Date <= @End";
            double totalGastos = await connection.ExecuteScalarAsync<double?>(expensesSql, new { Start = startOfMonth, End = endOfMonth }) ?? 0;

            var inventory = await GetMonthlyInventoryAsync(year, month);

            return new MonthlySummary
            {
                TotalVentas = totalVentas,
                TotalCompras = totalCompras,
                TotalGastos = totalGastos,
                InventarioInicial = inventory?.Valorization ?? 0
            };
        }

        public async Task<List<(int Year, int Month)>> GetAvailableMonthsAsync()
        {
            using var connection = DbContext.GetConnection();
            string sql = @"
                SELECT DISTINCT strftime('%Y', Date) as Year, strftime('%m', Date) as Month FROM DailyTransactions
                UNION
                SELECT CAST(Year AS TEXT), CAST(Month AS TEXT) FROM MonthlyInventories
                ORDER BY Year DESC, Month DESC";
            
            var results = await connection.QueryAsync<dynamic>(sql);
            var list = new List<(int, int)>();
            foreach (var r in results)
            {
                if (r.Year != null && r.Month != null)
                {
                    // Ensure two digit month formatting for parsing safety
                    string yStr = r.Year.ToString();
                    string mStr = r.Month.ToString();
                    if (int.TryParse(yStr, out int y) && int.TryParse(mStr, out int m))
                    {
                        if (!list.Contains((y, m)))
                            list.Add((y, m));
                    }
                }
            }
            return list;
        }

        public async Task<MonthlySummary> GetSummaryAsync(DateTime start, DateTime end)
        {
            using var connection = DbContext.GetConnection();
            var startStr = start.ToString("yyyy-MM-dd");
            var endStr = end.ToString("yyyy-MM-dd");

            string salesSql = "SELECT SUM(Amount) FROM DailyTransactions WHERE (Type = 'Ventas' OR Type IN ('VENTA C7', 'VENTA C SUR', 'VENTA V ALEMANA', 'EDUARDO RTO CC1', 'JULIO RTO CC2', 'ESTAY RTO', 'MORALES RTO', 'CLIENTES CREDITO', 'FABRICA GUIAS', 'FABRICA BOLETAS', 'VTA NEGRA')) AND Date >= @Start AND Date <= @End";
            double totalVentas = await connection.ExecuteScalarAsync<double?>(salesSql, new { Start = startStr, End = endStr }) ?? 0;

            string purchasesSql = "SELECT SUM(Amount) FROM DailyTransactions WHERE Type = 'Costos/compras' AND Date >= @Start AND Date <= @End";
            double totalCompras = await connection.ExecuteScalarAsync<double?>(purchasesSql, new { Start = startStr, End = endStr }) ?? 0;

            string expensesSql = "SELECT SUM(Amount) FROM DailyTransactions WHERE (Type IN ('Gastos generales', 'Remuneraciones', 'Gastos extra', 'IVA', 'Cotizaciones', 'Bencina') OR Type LIKE 'Remuneraciones - %' OR Type LIKE 'IVA - %' OR Type LIKE 'Cotizaciones - %' OR Type LIKE 'Bencina - %') AND Date >= @Start AND Date <= @End";
            double totalGastos = await connection.ExecuteScalarAsync<double?>(expensesSql, new { Start = startStr, End = endStr }) ?? 0;

            var inventory = await GetMonthlyInventoryAsync(start.Year, start.Month);

            return new MonthlySummary
            {
                TotalVentas = totalVentas,
                TotalCompras = totalCompras,
                TotalGastos = totalGastos,
                InventarioInicial = inventory?.Valorization ?? 0
            };
        }

        public async Task ClearAllDataAsync()
        {
            using var connection = DbContext.GetConnection();
            await connection.ExecuteAsync("DELETE FROM DailyTransactions");
            await connection.ExecuteAsync("DELETE FROM MonthlyInventories");
            // We keep categories, concepts, and vehicle plates, only clearing transactions
        }

        public async Task<IEnumerable<string>> GetVehiclePlatesAsync()
        {
            using var connection = DbContext.GetConnection();
            await connection.OpenAsync();
            await DbContext.SeedTemplateAndPlatesAsync(connection);
            string sql = "SELECT Plate FROM VehiclePlates ORDER BY Plate ASC";
            return await connection.QueryAsync<string>(sql);
        }

        public async Task AddVehiclePlateAsync(string plate)
        {
            using var connection = DbContext.GetConnection();
            await connection.OpenAsync();
            await DbContext.SeedTemplateAndPlatesAsync(connection);
            await connection.ExecuteAsync("INSERT OR IGNORE INTO VehiclePlates (Plate) VALUES (@Plate)", new { Plate = plate });

            string bencinaType = $"Bencina - {plate}";
            await connection.ExecuteAsync("INSERT OR IGNORE INTO TemplateConcepts (Type, Concept) VALUES (@Type, 'Combustible')", new { Type = bencinaType });
            await connection.ExecuteAsync("INSERT OR IGNORE INTO TemplateConcepts (Type, Concept) VALUES (@Type, 'Reparación')", new { Type = bencinaType });
        }

        public async Task DeleteVehiclePlateAsync(string plate)
        {
            using var connection = DbContext.GetConnection();
            await connection.OpenAsync();
            await connection.ExecuteAsync("DELETE FROM VehiclePlates WHERE Plate = @Plate COLLATE NOCASE", new { Plate = plate });
            string bencinaType = $"Bencina - {plate}";
            await connection.ExecuteAsync("DELETE FROM TemplateConcepts WHERE Type = @Type COLLATE NOCASE", new { Type = bencinaType });
        }

        public async Task<IEnumerable<TemplateConcept>> GetTemplateConceptsAsync()
        {
            using var connection = DbContext.GetConnection();
            await connection.OpenAsync();
            await DbContext.SeedTemplateAndPlatesAsync(connection);
            string sql = "SELECT Id, Type, Concept FROM TemplateConcepts ORDER BY Type ASC, Concept ASC";
            return await connection.QueryAsync<TemplateConcept>(sql);
        }

        public async Task AddTemplateConceptAsync(string type, string concept)
        {
            using var connection = DbContext.GetConnection();
            await connection.OpenAsync();
            await DbContext.SeedTemplateAndPlatesAsync(connection);
            string sql = "INSERT OR IGNORE INTO TemplateConcepts (Type, Concept) VALUES (@Type, @Concept)";
            await connection.ExecuteAsync(sql, new { Type = type.Trim(), Concept = concept.Trim() });
        }

        public async Task DeleteTemplateConceptAsync(string type, string concept)
        {
            using var connection = DbContext.GetConnection();
            await connection.OpenAsync();
            string sql = "DELETE FROM TemplateConcepts WHERE Type = @Type COLLATE NOCASE AND Concept = @Concept COLLATE NOCASE";
            await connection.ExecuteAsync(sql, new { Type = type.Trim(), Concept = concept.Trim() });
        }
    }
}
