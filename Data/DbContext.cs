using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Dapper;

namespace ControlGastosDiarios.Data
{
    public static class DbContext
    {
        public static string AppDataPath
        {
            get
            {
                string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ControlGastosDiarios");
                if (!Directory.Exists(path)) Directory.CreateDirectory(path);
                return path;
            }
        }

        private static string DbPath => Path.Combine(AppDataPath, "gastos.db");
        private static string ConnectionString => $"Data Source={DbPath}";

        public static SqliteConnection GetConnection() => new SqliteConnection(ConnectionString);

        public static async Task BackupDatabaseAsync(string? customName = null)
        {
            try
            {
                string backupDir = Path.Combine(AppDataPath, "backups");
                if (!Directory.Exists(backupDir)) Directory.CreateDirectory(backupDir);

                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string namePart = string.IsNullOrWhiteSpace(customName) ? "automatico" : customName.Trim().Replace(" ", "_");
                string backupPath = Path.Combine(backupDir, $"gastos_{namePart}_{timestamp}.db");

                SqliteConnection.ClearAllPools();
                using (var source = new SqliteConnection(ConnectionString))
                using (var destination = new SqliteConnection($"Data Source={backupPath}"))
                {
                    await source.OpenAsync();
                    await destination.OpenAsync();
                    source.BackupDatabase(destination);
                }
                
                // Keep last 20 backups
                var files = new DirectoryInfo(backupDir).GetFiles("*.db")
                                                        .OrderByDescending(f => f.CreationTime)
                                                        .Skip(20);
                foreach (var file in files) file.Delete();
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Backup error: {ex.Message}");
            }
        }

        public static async Task RestoreDatabaseAsync(string sourcePath)
        {
            if (!File.Exists(sourcePath))
                throw new FileNotFoundException("El archivo de respaldo no existe.", sourcePath);

            SqliteConnection.ClearAllPools();
            await Task.Delay(500); 
            File.Copy(sourcePath, DbPath, overwrite: true);
        }

        public static async Task InitializeDatabaseAsync()
        {
            using var connection = GetConnection();
            await connection.OpenAsync();

            string sql = @"
                CREATE TABLE IF NOT EXISTS ConceptCategories (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Name TEXT NOT NULL,
                    Type TEXT NOT NULL
                );

                CREATE TABLE IF NOT EXISTS Concepts (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    CategoryId INTEGER NOT NULL,
                    Name TEXT NOT NULL,
                    IsActive INTEGER DEFAULT 1,
                    FOREIGN KEY (CategoryId) REFERENCES ConceptCategories(Id)
                );

                CREATE TABLE IF NOT EXISTS DailyTransactions (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Date TEXT NOT NULL,
                    Type TEXT NOT NULL DEFAULT 'Gasto',
                    Concept TEXT NOT NULL DEFAULT '',
                    Amount REAL NOT NULL DEFAULT 0,
                    Notes TEXT
                );

                CREATE TABLE IF NOT EXISTS MonthlyInventories (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Year INTEGER NOT NULL,
                    Month INTEGER NOT NULL,
                    Valorization REAL NOT NULL DEFAULT 0,
                    Notes TEXT,
                    UNIQUE(Year, Month)
                );

                CREATE TABLE IF NOT EXISTS VehiclePlates (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Plate TEXT NOT NULL UNIQUE COLLATE NOCASE
                );

                CREATE TABLE IF NOT EXISTS TemplateConcepts (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Type TEXT NOT NULL COLLATE NOCASE,
                    Concept TEXT NOT NULL COLLATE NOCASE,
                    UNIQUE(Type, Concept)
                );

                CREATE TABLE IF NOT EXISTS AppSettings (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );
            ";

            await connection.ExecuteAsync(sql);

            // Migration for DailyTransactions
            var checkColumn = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM pragma_table_info('DailyTransactions') WHERE name='Type'");
            if (checkColumn == 0)
            {
                await connection.ExecuteAsync("ALTER TABLE DailyTransactions ADD COLUMN Type TEXT DEFAULT 'Gasto'");
                await connection.ExecuteAsync("ALTER TABLE DailyTransactions ADD COLUMN Concept TEXT DEFAULT ''");
                
                await connection.ExecuteAsync(@"
                    UPDATE DailyTransactions 
                    SET 
                        Type = CASE WHEN (SELECT CategoryId FROM Concepts WHERE Id = DailyTransactions.ConceptId) = 1 THEN 'Ventas' ELSE 'Gastos generales' END,
                        Concept = (SELECT Name FROM Concepts WHERE Id = DailyTransactions.ConceptId)
                ");
            }

            // Migrate any old 'Venta' or 'Gasto' records to the new types
            await connection.ExecuteAsync("UPDATE DailyTransactions SET Type = 'Ventas' WHERE Type = 'Venta'");
            await connection.ExecuteAsync("UPDATE DailyTransactions SET Type = 'Gastos generales' WHERE Type = 'Gasto'");

            // Fix the sample data that might have been entirely migrated to "Gastos generales"
            await connection.ExecuteAsync("UPDATE DailyTransactions SET Type = 'Costos/compras' WHERE Type = 'Gastos generales' AND Concept LIKE 'Proveedor%'");
            await connection.ExecuteAsync("UPDATE DailyTransactions SET Type = 'Gastos extra' WHERE Type = 'Gastos generales' AND Concept = 'Gastos Boletas'");
            await connection.ExecuteAsync("UPDATE DailyTransactions SET Type = 'Remuneraciones' WHERE Type = 'Gastos generales' AND Concept IN ('Sueldos', 'Anticipos', 'Imposiciones')");

            await SeedBaseCategoriesAsync(connection);
            await SeedTemplateAndPlatesAsync(connection);
        }

        public static async Task SeedTemplateAndPlatesAsync(SqliteConnection connection)
        {
            await connection.ExecuteAsync(@"
                CREATE TABLE IF NOT EXISTS VehiclePlates (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Plate TEXT NOT NULL UNIQUE COLLATE NOCASE
                );
                CREATE TABLE IF NOT EXISTS TemplateConcepts (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    Type TEXT NOT NULL COLLATE NOCASE,
                    Concept TEXT NOT NULL COLLATE NOCASE,
                    UNIQUE(Type, Concept)
                );
                CREATE TABLE IF NOT EXISTS AppSettings (
                    Key TEXT PRIMARY KEY,
                    Value TEXT NOT NULL
                );
            ");

            var platesSeeded = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM AppSettings WHERE Key = 'PlatesSeeded_v1'");
            if (platesSeeded == 0)
            {
                string[] defaultPlates = new[]
                {
                    "MORALES",
                    "JULIO PPU PRYS50",
                    "JULIO PPU KTDY25",
                    "BENJAMIN/ PPU RSGS10",
                    "EDUARDO/ PPU STLB43",
                    "VIÑA WFBV69"
                };

                foreach (var plate in defaultPlates)
                {
                    await connection.ExecuteAsync("INSERT OR IGNORE INTO VehiclePlates (Plate) VALUES (@Plate)", new { Plate = plate });
                }

                await connection.ExecuteAsync("INSERT OR REPLACE INTO AppSettings (Key, Value) VALUES ('PlatesSeeded_v1', '1')");
            }

            var templatesSeeded = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM AppSettings WHERE Key = 'TemplatesSeeded_v1'");
            if (templatesSeeded == 0)
            {
                var defaultTemplates = new (string Type, string Concept)[]
                {
                    // Ventas
                    ("VENTA C7", "PAST.Y CAF.EDITH MAYNOU BER."),
                    ("VENTA C SUR", "COMERCIAL SAN JOAQUIN SPA"),
                    ("VENTA V ALEMANA", "VIVIANA GUARDA A. E.I.R.L."),
                    ("EDUARDO RTO CC1", "EDUARDO RTO CC1"),
                    ("JULIO RTO CC2", "JULIO RTO CC2"),
                    ("ESTAY RTO", "ESTAY RTO"),
                    ("MORALES RTO", "MORALES RTO"),
                    ("CLIENTES CREDITO", "CLIENTES CREDITO"),
                    ("FABRICA GUIAS", "FABRICA GUIAS"),
                    ("FABRICA BOLETAS", "FABRICA BOLETAS"),
                    ("VTA NEGRA", "VTA NEGRA"),

                    // Costos/compras (Proveedores)
                    ("Costos/compras", "ALVI"),
                    ("Costos/compras", "BENBO TRES SPA"),
                    ("Costos/compras", "COLLICO"),
                    ("Costos/compras", "COMERCIAL CONTRERAS"),
                    ("Costos/compras", "COMPRA NEGRA"),
                    ("Costos/compras", "COMSAL"),
                    ("Costos/compras", "DICOPAS"),
                    ("Costos/compras", "DITAGO"),
                    ("Costos/compras", "FERNANDO PACHECO- ETIQUETA"),
                    ("Costos/compras", "HACE"),
                    ("Costos/compras", "HERMOSILLA"),
                    ("Costos/compras", "ING Y LOG CABRERA SPA"),
                    ("Costos/compras", "LA TRIGUEÑA"),
                    ("Costos/compras", "LEONEL VARGAS"),
                    ("Costos/compras", "MYLPAN"),
                    ("Costos/compras", "PATRICIO AGUIRRE"),
                    ("Costos/compras", "PLASTIGEN"),
                    ("Costos/compras", "PROPAN"),
                    ("Costos/compras", "PURATOS"),
                    ("Costos/compras", "SAN CRISTOBAL"),
                    ("Costos/compras", "SOC COM SOTO"),

                    // Gastos generales
                    ("Gastos generales", "ARRIENDO BODEGA"),
                    ("Gastos generales", "BANCO DE SANTANDER"),
                    ("Gastos generales", "CHILQUINTA"),
                    ("Gastos generales", "CONTADOR"),
                    ("Gastos generales", "ENTEL"),
                    ("Gastos generales", "ESVAL"),
                    ("Gastos generales", "FEPAN"),
                    ("Gastos generales", "FULL CAM"),
                    ("Gastos generales", "FUMIGACION"),
                    ("Gastos generales", "GAS"),
                    ("Gastos generales", "GRENKE"),
                    ("Gastos generales", "OFICINA VIRTUAL"),
                    ("Gastos generales", "SEGURO"),

                    // Bencina por Patente (Camionetas)
                    ("Bencina - MORALES", "Combustible"),
                    ("Bencina - MORALES", "Reparación"),
                    ("Bencina - JULIO PPU PRYS50", "Combustible"),
                    ("Bencina - JULIO PPU PRYS50", "Reparación"),
                    ("Bencina - JULIO PPU KTDY25", "Combustible"),
                    ("Bencina - JULIO PPU KTDY25", "Reparación"),
                    ("Bencina - JULIO PPU KTDY25", "Arriendo Camioneta"),
                    ("Bencina - BENJAMIN/ PPU RSGS10", "Combustible"),
                    ("Bencina - BENJAMIN/ PPU RSGS10", "Reparación"),
                    ("Bencina - EDUARDO/ PPU STLB43", "Combustible"),
                    ("Bencina - EDUARDO/ PPU STLB43", "Reparación"),
                    ("Bencina - VIÑA WFBV69", "Combustible"),
                    ("Bencina - VIÑA WFBV69", "Reparación"),

                    // Gastos extra
                    ("Gastos extra", "ALMACEN"),
                    ("Gastos extra", "BAJADA PAN C7"),
                    ("Gastos extra", "BAZAR"),
                    ("Gastos extra", "CELULAR VENTAS-JORGE"),
                    ("Gastos extra", "ESTACIONAMIENTO"),
                    ("Gastos extra", "FARMACIA"),
                    ("Gastos extra", "FERRETERIA"),
                    ("Gastos extra", "GASFITER"),
                    ("Gastos extra", "GENERADOR"),
                    ("Gastos extra", "JARDINERO"),
                    ("Gastos extra", "LAVADO CAMIONETA"),
                    ("Gastos extra", "MERCADO LIBRE"),
                    ("Gastos extra", "REPARACIONES Y OTROS"),
                    ("Gastos extra", "RETIRO ESCOMBROS"),
                    ("Gastos extra", "UBER"),

                    // IVA
                    ("IVA - Fabrica", "IVA FABRICA"),
                    ("IVA - Transporte San Sebastian", "IVA TRANSPORTE SAN SEBASTIAN"),

                    // Cotizaciones
                    ("Cotizaciones - Fabrica", "COTIZACIONES FABRICA"),
                    ("Cotizaciones - Transporte San Sebastian", "COTIZACIONES TRANSPORTE SAN SEBASTIAN"),

                    // Remuneraciones
                    ("Remuneraciones - Administrativo", "ANDREA TREJO"),
                    ("Remuneraciones - Administrativo", "JORGE ACEVEDO"),
                    ("Remuneraciones - Administrativo", "SEBASTIAN TAPIA"),
                    ("Remuneraciones - Aseo", "ALEJANDRA"),
                    ("Remuneraciones - Aseo", "JUAN MOLINA"),
                    ("Remuneraciones - Cajera", "JEANETTE DIAZ"),
                    ("Remuneraciones - Chofer", "BENJAMIN MORA"),
                    ("Remuneraciones - Chofer", "EDUARDO TORRES"),
                    ("Remuneraciones - Chofer", "JULIO MONDACA"),
                    ("Remuneraciones - Chofer", "MARCELO LOPEZ"),
                    ("Remuneraciones - Despacho", "HECTOR VARGAS"),
                    ("Remuneraciones - Envasacor", "MATIAS LOPEZ"),
                    ("Remuneraciones - Panificador", "ABEL MELLA"),
                    ("Remuneraciones - Panificador", "ALBERTO AGUILARTE"),
                    ("Remuneraciones - Panificador", "CLAUDIO BARBERIS"),
                    ("Remuneraciones - Panificador", "CRISTIAN VERDEJO"),
                    ("Remuneraciones - Panificador", "DOMINGO MANZO"),
                    ("Remuneraciones - Panificador", "EDUARDO"),
                    ("Remuneraciones - Panificador", "HECTOR GARCES"),
                    ("Remuneraciones - Panificador", "JORGE CISTERNAS"),
                    ("Remuneraciones - Panificador", "JOSE CASTRO"),
                    ("Remuneraciones - Panificador", "JUAN ALVARADO"),
                    ("Remuneraciones - Panificador", "JUAN BETANCUR"),
                    ("Remuneraciones - Panificador", "JUAN ORELLANA"),
                    ("Remuneraciones - Panificador", "LUIS GARCIA"),
                    ("Remuneraciones - Panificador", "LUIS MUÑOZ"),
                    ("Remuneraciones - Panificador", "LUIS VILLEGAS"),
                    ("Remuneraciones - Panificador", "NICOLAS GONZALEZ"),
                    ("Remuneraciones - Panificador", "PATRICIO AYUDANTE"),
                    ("Remuneraciones - Panificador", "PATRICIO HENRIQUEZ")
                };

                using var tx = connection.BeginTransaction();
                foreach (var item in defaultTemplates)
                {
                    await connection.ExecuteAsync(
                        "INSERT OR IGNORE INTO TemplateConcepts (Type, Concept) VALUES (@Type, @Concept)",
                        new { item.Type, item.Concept },
                        tx);
                }
                await connection.ExecuteAsync("INSERT OR REPLACE INTO AppSettings (Key, Value) VALUES ('TemplatesSeeded_v1', '1')", transaction: tx);
                tx.Commit();
            }

            // Ensure any additional user-added vehicle plates also have default template rows if none exist
            var allPlates = await connection.QueryAsync<string>("SELECT Plate FROM VehiclePlates");
            foreach (var p in allPlates)
            {
                string bencinaType = $"Bencina - {p}";
                var existingForPlate = await connection.ExecuteScalarAsync<int>(
                    "SELECT COUNT(*) FROM TemplateConcepts WHERE Type = @Type COLLATE NOCASE",
                    new { Type = bencinaType });
                if (existingForPlate == 0)
                {
                    await connection.ExecuteAsync("INSERT OR IGNORE INTO TemplateConcepts (Type, Concept) VALUES (@Type, 'Combustible')", new { Type = bencinaType });
                    await connection.ExecuteAsync("INSERT OR IGNORE INTO TemplateConcepts (Type, Concept) VALUES (@Type, 'Reparación')", new { Type = bencinaType });
                }
            }
        }

        private static async Task SeedBaseCategoriesAsync(SqliteConnection connection)
        {

            // Seed Categories
            var categoriesCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM ConceptCategories");
            if (categoriesCount == 0)
            {
                string seedCategories = @"
                    INSERT INTO ConceptCategories (Id, Name, Type) VALUES (1, 'Ventas', 'Ingreso');
                    INSERT INTO ConceptCategories (Id, Name, Type) VALUES (2, 'Compras', 'Egreso');
                    INSERT INTO ConceptCategories (Id, Name, Type) VALUES (3, 'Gastos/Sueldos/Servicios', 'Egreso');
                ";
                await connection.ExecuteAsync(seedCategories);
            }

            // Seed Concepts
            var conceptsCount = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM Concepts");
            if (conceptsCount == 0)
            {
                string seedConcepts = @"
                    -- Ventas
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (1, 'Ventas Panaderia', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (1, 'Ventas Reparto 1', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (1, 'Ventas Reparto 2', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (1, 'Ventas Reparto 3', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (1, 'Ventas Reparto 4', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (1, 'Ventas Reparto 5', 1);

                    -- Compras (Proveedores)
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (2, 'Proveedor 1', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (2, 'Proveedor 2', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (2, 'Proveedor 3', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (2, 'Proveedor 4', 1);

                    -- Gastos, Sueldos y Servicios
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Gastos Boletas', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Luz', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Agua', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Cable', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Honorarios', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Anticipos', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Sueldos', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'IVA', 1);
                    INSERT INTO Concepts (CategoryId, Name, IsActive) VALUES (3, 'Imposiciones', 1);
                ";
                await connection.ExecuteAsync(seedConcepts);
            }
        }
    }
}
