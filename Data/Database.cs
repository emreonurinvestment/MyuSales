using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.Linq;

namespace MyuSales.Data
{
    public static class Database
    {
        // DB konum & bağlantı
        static readonly string DbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "MyuSales.db");
        static readonly string ConnStr = $"Data Source={DbPath};Version=3;";

        // Kasa yöntemleri ve masraf kategorileri
        public static readonly string[] CashMethods = new[] { "cash", "airtel", "mtn", "bank", "swipe" };
        public static readonly string[] ExpenseCategories = new[] { "Ofis ödemeleri", "Genel", "Diğer" };

        // === Telefon Formatlama ===
        /// <summary>
        /// Telefon numarasını "0xxx xxx xxx" formatına çevirir.
        /// Sadece rakamları alır, 9 haneli ise başına 0 ekler, 10 haneli ise formatlar.
        /// </summary>
        public static string FormatPhoneNumber(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return "";
            
            // Sadece rakamları al
            var digits = new string(phone.Where(char.IsDigit).ToArray());
            if (digits.Length == 0) return "";
            
            // 9 haneli ise başına 0 ekle
            if (digits.Length == 9) digits = "0" + digits;
            
            // 10 haneli değilse orijinal değeri döndür (geçersiz format)
            if (digits.Length != 10) return phone;
            
            // Formatla: 0xxx xxx xxx
            return $"{digits.Substring(0, 4)} {digits.Substring(4, 3)} {digits.Substring(7, 3)}";
        }

        /// <summary>
        /// Formatlanmış telefon numarasından sadece rakamları çıkarır (veritabanına kaydetmek için).
        /// </summary>
        public static string NormalizePhoneNumber(string? phone)
        {
            if (string.IsNullOrWhiteSpace(phone)) return "";
            var digits = new string(phone.Where(char.IsDigit).ToArray());
            if (digits.Length == 9) digits = "0" + digits;
            return digits;
        }

        // === DB aç ===
        private static SQLiteConnection Open()
        {
            var con = new SQLiteConnection(ConnStr);
            con.Open();
            using (var cmd = con.CreateCommand())
            {
                cmd.CommandText = @"
PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;";
                cmd.ExecuteNonQuery();
            }
            return con;
        }

        // === Şema & tohumlar ===
        public static void Initialize()
        {
            if (!File.Exists(DbPath)) SQLiteConnection.CreateFile(DbPath);
            using var con = Open();

            // ------- Ana tablolar -------
            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Customers(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL,
    Phone TEXT NULL,
    Address TEXT NULL
);", con)) { cmd.ExecuteNonQuery(); }

            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Sales(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    CustomerId INTEGER NOT NULL,
    ReceiptNo TEXT NOT NULL,
    ProductName TEXT NOT NULL,
    Unit TEXT NOT NULL,               -- pcs|sqm
    UnitPerSqm REAL NULL,
    Quantity REAL NOT NULL,
    Price REAL NOT NULL,
    OrderDate TEXT NOT NULL,
    TotalAmount REAL NULL,
    FOREIGN KEY(CustomerId) REFERENCES Customers(Id)
);", con)) { cmd.ExecuteNonQuery(); }

            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Payments(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    SaleId INTEGER NOT NULL,
    Amount REAL NOT NULL,
    PaymentDate TEXT NOT NULL
);", con)) { cmd.ExecuteNonQuery(); }

            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Deliveries(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    SaleId INTEGER NOT NULL,
    DeliveredQty REAL NOT NULL,
    DeliveryDate TEXT NOT NULL,
    FOREIGN KEY(SaleId) REFERENCES Sales(Id)
);", con)) { cmd.ExecuteNonQuery(); }

            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS SaleItems(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    SaleId INTEGER NOT NULL,
    ProductName TEXT NOT NULL,
    Unit TEXT NOT NULL,               -- pcs|sqm
    UnitPerSqm REAL NULL,
    Quantity REAL NOT NULL,
    Price REAL NOT NULL,
    TotalAmount REAL NOT NULL,
    FOREIGN KEY(SaleId) REFERENCES Sales(Id)
);", con)) { cmd.ExecuteNonQuery(); }

            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Products(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE,
    DefaultUnit TEXT NOT NULL,            -- pcs|sqm
    DefaultUnitPerSqm REAL NULL,
    IsActive INTEGER NOT NULL DEFAULT 1
);", con)) { cmd.ExecuteNonQuery(); }

            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS StockIns(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ProductId INTEGER NOT NULL,
    Quantity REAL NOT NULL,
    StockDate TEXT NOT NULL,
    Note TEXT NULL,
    FOREIGN KEY(ProductId) REFERENCES Products(Id)
);", con)) { cmd.ExecuteNonQuery(); }

            using (var cmd = new SQLiteCommand("CREATE INDEX IF NOT EXISTS idx_products_name_nc ON Products(Name COLLATE NOCASE);", con))
            { cmd.ExecuteNonQuery(); }

            // TotalAmount boşsa doldur (idempotent)
            using (var cmd = new SQLiteCommand(@"
UPDATE Sales
   SET TotalAmount = IFNULL(TotalAmount, 0)
       + CASE WHEN IFNULL(TotalAmount,0)=0 THEN IFNULL(Price,0)*IFNULL(Quantity,0) ELSE 0 END;", con))
            { cmd.ExecuteNonQuery(); }

            // Sales → Products seed (eksikleri ekle)
            using (var cmd = new SQLiteCommand(@"
INSERT INTO Products(Name, DefaultUnit, DefaultUnitPerSqm, IsActive)
SELECT s.ProductName,
       COALESCE((
           SELECT Unit FROM Sales
           WHERE LOWER(ProductName)=LOWER(s.ProductName)
           GROUP BY Unit ORDER BY COUNT(*) DESC LIMIT 1
       ), 'pcs') AS DefaultUnit,
       (SELECT UnitPerSqm FROM Sales
        WHERE LOWER(ProductName)=LOWER(s.ProductName) AND UnitPerSqm IS NOT NULL
        ORDER BY Id DESC LIMIT 1),
       1
FROM (SELECT DISTINCT TRIM(ProductName) AS ProductName FROM Sales WHERE IFNULL(TRIM(ProductName),'')<>'') s
LEFT JOIN Products p ON LOWER(p.Name)=LOWER(s.ProductName)
WHERE p.Id IS NULL;", con))
            { cmd.ExecuteNonQuery(); }

            // ------- Kasa / Masraf genişletmeleri -------
            // Payments → PaymentMethod
            try { using var alter = new SQLiteCommand("ALTER TABLE Payments ADD COLUMN PaymentMethod TEXT;", con); alter.ExecuteNonQuery(); } catch { }
            using (var cmd = new SQLiteCommand("UPDATE Payments SET PaymentMethod=COALESCE(PaymentMethod,'cash');", con))
            { cmd.ExecuteNonQuery(); }

            // Suppliers
            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Suppliers(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE
);", con)) { cmd.ExecuteNonQuery(); }

            // Expenses (DocNo/Vendor eski; bırakıldı. SupplierId yeni.)
            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS Expenses(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    ExpenseDate TEXT NOT NULL,
    Method TEXT NOT NULL,                  -- cash|airtel|mtn|bank|swipe
    Amount REAL NOT NULL,
    Category TEXT NULL,                    -- Ofis ödemeleri|Genel|Diğer
    Description TEXT NULL,
    Vendor TEXT NULL,
    DocNo TEXT NULL
);", con)) { cmd.ExecuteNonQuery(); }
            try { using var alter = new SQLiteCommand("ALTER TABLE Expenses ADD COLUMN SupplierId INTEGER NULL;", con); alter.ExecuteNonQuery(); } catch { }

            // Sales → Note sütunu
            try { using var alter = new SQLiteCommand("ALTER TABLE Sales ADD COLUMN Note TEXT NULL;", con); alter.ExecuteNonQuery(); } catch { }

            // Eski Vendor metinlerini Suppliers’a taşı (idempotent)
            using (var cmd = new SQLiteCommand(@"
INSERT INTO Suppliers(Name)
SELECT DISTINCT TRIM(Vendor) FROM Expenses
WHERE IFNULL(TRIM(Vendor),'')<>''
  AND NOT EXISTS(SELECT 1 FROM Suppliers s WHERE LOWER(s.Name)=LOWER(TRIM(Vendor)));", con))
            { cmd.ExecuteNonQuery(); }
            using (var cmd = new SQLiteCommand(@"
UPDATE Expenses
   SET SupplierId = (SELECT Id FROM Suppliers s WHERE LOWER(s.Name)=LOWER(TRIM(Expenses.Vendor)))
 WHERE SupplierId IS NULL AND IFNULL(TRIM(Vendor),'')<>'';", con))
            { cmd.ExecuteNonQuery(); }

            // CashLedger
            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS CashLedger(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    TxType TEXT NOT NULL,                  -- IN | OUT
    Source TEXT NOT NULL,                  -- PAYMENT | EXPENSE | ADJUST
    RefId INTEGER NULL,
    Method TEXT NOT NULL,
    Amount REAL NOT NULL,
    TxDate TEXT NOT NULL,
    Note TEXT NULL
);
CREATE INDEX IF NOT EXISTS idx_cashledger_date ON CashLedger(TxDate);
CREATE INDEX IF NOT EXISTS idx_cashledger_source ON CashLedger(Source,RefId);
", con)) { cmd.ExecuteNonQuery(); }

            // Triggers: Payments → CashLedger (IN)
            using (var cmd = new SQLiteCommand(@"
CREATE TRIGGER IF NOT EXISTS trg_pay_ins AFTER INSERT ON Payments
BEGIN
    INSERT INTO CashLedger(TxType,Source,RefId,Method,Amount,TxDate,Note)
    VALUES('IN','PAYMENT',NEW.Id, COALESCE(NEW.PaymentMethod,'cash'), NEW.Amount, NEW.PaymentDate, 'SaleId='||NEW.SaleId);
END;", con)) { cmd.ExecuteNonQuery(); }
            using (var cmd = new SQLiteCommand(@"
CREATE TRIGGER IF NOT EXISTS trg_pay_upd AFTER UPDATE OF Amount, PaymentDate, PaymentMethod ON Payments
BEGIN
    UPDATE CashLedger
       SET Method=COALESCE(NEW.PaymentMethod,'cash'),
           Amount=NEW.Amount,
           TxDate=NEW.PaymentDate
     WHERE Source='PAYMENT' AND RefId=NEW.Id;
END;", con)) { cmd.ExecuteNonQuery(); }
            using (var cmd = new SQLiteCommand(@"
CREATE TRIGGER IF NOT EXISTS trg_pay_del AFTER DELETE ON Payments
BEGIN
    DELETE FROM CashLedger WHERE Source='PAYMENT' AND RefId=OLD.Id;
END;", con)) { cmd.ExecuteNonQuery(); }

            // Triggers: Expenses → CashLedger (OUT)
            using (var cmd = new SQLiteCommand(@"
CREATE TRIGGER IF NOT EXISTS trg_exp_ins AFTER INSERT ON Expenses
BEGIN
    INSERT INTO CashLedger(TxType,Source,RefId,Method,Amount,TxDate,Note)
    VALUES('OUT','EXPENSE',NEW.Id, NEW.Method, NEW.Amount, NEW.ExpenseDate,
           COALESCE(NEW.Category,'') || CASE WHEN NEW.Description IS NOT NULL AND NEW.Description<>'' THEN ' - '||NEW.Description ELSE '' END);
END;", con)) { cmd.ExecuteNonQuery(); }
            using (var cmd = new SQLiteCommand(@"
CREATE TRIGGER IF NOT EXISTS trg_exp_upd AFTER UPDATE OF ExpenseDate, Method, Amount, Category, Description ON Expenses
BEGIN
    UPDATE CashLedger
       SET Method=NEW.Method,
           Amount=NEW.Amount,
           TxDate=NEW.ExpenseDate,
           Note=COALESCE(NEW.Category,'') || CASE WHEN NEW.Description IS NOT NULL AND NEW.Description<>'' THEN ' - '||NEW.Description ELSE '' END
     WHERE Source='EXPENSE' AND RefId=NEW.Id;
END;", con)) { cmd.ExecuteNonQuery(); }
            using (var cmd = new SQLiteCommand(@"
CREATE TRIGGER IF NOT EXISTS trg_exp_del AFTER DELETE ON Expenses
BEGIN
    DELETE FROM CashLedger WHERE Source='EXPENSE' AND RefId=OLD.Id;
END;", con)) { cmd.ExecuteNonQuery(); }


            // View: vCashLedger_All (Payments IN + Expenses OUT) — avoids backfill need
            using (var cmd = new SQLiteCommand(@"
CREATE VIEW IF NOT EXISTS vCashLedger_All AS
SELECT 
    (100000000 + p.Id) AS Id,
    'IN'               AS TxType,
    'PAYMENT'          AS Source,
    p.Id               AS RefId,
    COALESCE(p.PaymentMethod,'cash') AS Method,
    p.Amount           AS Amount,
    date(p.PaymentDate) AS TxDate,
    'SaleId=' || p.SaleId || COALESCE(' (' || s.ReceiptNo || ')','') AS Note
FROM Payments p
LEFT JOIN Sales s ON s.Id = p.SaleId
UNION ALL
SELECT
    (200000000 + e.Id) AS Id,
    'OUT'              AS TxType,
    'EXPENSE'          AS Source,
    e.Id               AS RefId,
    e.Method           AS Method,
    e.Amount           AS Amount,
    date(e.ExpenseDate) AS TxDate,
    COALESCE(e.Category,'') || CASE WHEN e.Description IS NOT NULL AND TRIM(e.Description)<>'' THEN ' - '||e.Description ELSE '' END AS Note
FROM Expenses e;", con)) { cmd.ExecuteNonQuery(); }

            // ---- Admin Panel tabloları ----
            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS PaymentMethods(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE,
    IsActive INTEGER NOT NULL DEFAULT 1
);", con)) { cmd.ExecuteNonQuery(); }

            foreach (var m in CashMethods)
            {
                using var seed = new SQLiteCommand("INSERT OR IGNORE INTO PaymentMethods(Name, IsActive) VALUES(@n,1);", con);
                seed.Parameters.AddWithValue("@n", m);
                seed.ExecuteNonQuery();
            }

            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS ExpenseCategories(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE,
    IsActive INTEGER NOT NULL DEFAULT 1
);", con)) { cmd.ExecuteNonQuery(); }

            // Index & migration
            ApplyIndicesAndMigrations(con);
        }

        // ---------------- Customers ----------------
        public class CustomerRow
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public string? Phone { get; set; }
            public string? Address { get; set; }
            public string DisplayName => string.IsNullOrWhiteSpace(Phone) ? Name : $"{Name} - {FormatPhoneNumber(Phone)}";
        }

        public static List<CustomerRow> GetCustomers(string? search = null)
        {
            var list = new List<CustomerRow>();
            using var con = Open();
            var where = "1=1";
            if (!string.IsNullOrWhiteSpace(search))
            {
                where += " AND (Name LIKE @q OR IFNULL(Phone,'') LIKE @q)";
            }
            using var cmd = new SQLiteCommand($"SELECT Id, Name, Phone, Address FROM Customers WHERE {where} ORDER BY Name COLLATE NOCASE;", con);
            if (!string.IsNullOrWhiteSpace(search))
            {
                cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");
            }
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new CustomerRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    Name = Convert.ToString(r["Name"]) ?? "",
                    Phone = r["Phone"] is DBNull ? null : Convert.ToString(r["Phone"]),
                    Address = r["Address"] is DBNull ? null : Convert.ToString(r["Address"])
                });
            }
            return list;
        }

        public static int GetOrCreateCustomerId(string name, string? phone, string? address)
        {
            using var con = Open();
            using (var find = new SQLiteCommand("SELECT Id FROM Customers WHERE LOWER(Name)=LOWER(@n) LIMIT 1;", con))
            {
                find.Parameters.AddWithValue("@n", (name ?? "").Trim());
                var o = find.ExecuteScalar();
                if (o != null && o != DBNull.Value) return Convert.ToInt32(o);
            }
            using (var ins = new SQLiteCommand("INSERT INTO Customers(Name,Phone,Address) VALUES(@n,@p,@a); SELECT last_insert_rowid();", con))
            {
                ins.Parameters.AddWithValue("@n", (name ?? "").Trim());
                ins.Parameters.AddWithValue("@p", (object?)phone ?? DBNull.Value);
                ins.Parameters.AddWithValue("@a", (object?)address ?? DBNull.Value);
                var idObj = ins.ExecuteScalar();
                return Convert.ToInt32(Convert.ToInt64(idObj));
            }
        }

        public static void UpdateCustomer(int id, string name, string? phone, string? address)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("UPDATE Customers SET Name=@n, Phone=@p, Address=@a WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@n", (name ?? "").Trim());
            cmd.Parameters.AddWithValue("@p", (object?)phone ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a", (object?)address ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        public static bool HasCustomerOrders(int customerId)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("SELECT COUNT(*) FROM Sales WHERE CustomerId=@id;", con);
            cmd.Parameters.AddWithValue("@id", customerId);
            var count = Convert.ToInt32(cmd.ExecuteScalar());
            return count > 0;
        }

        public static bool DeleteCustomer(int customerId, out string reason)
        {
            reason = "";
            using var con = Open();
            
            // Müşterinin siparişi var mı kontrol et
            if (HasCustomerOrders(customerId))
            {
                reason = "Bu müşterinin kayıtlı siparişleri bulunmaktadır. Silinemez.";
                return false;
            }

            // Müşteriyi sil
            using var cmd = new SQLiteCommand("DELETE FROM Customers WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", customerId);
            var rowsAffected = cmd.ExecuteNonQuery();
            
            if (rowsAffected == 0)
            {
                reason = "Müşteri bulunamadı.";
                return false;
            }

            return true;
        }

        // ---------------- Sales ----------------
        public static void AddSale(int customerId, string receiptNo, string productName, string unit, double? unitPerSqm, double quantity, double price, DateTime date)
            => AddSaleTotal(customerId, receiptNo, productName, unit, unitPerSqm, quantity, date, price * quantity);

        public static void AddSaleTotal(int customerId, string receiptNo, string productName, string unit, double? unitPerSqm, double quantity, DateTime date, double totalAmount)
        {
            // Backward compatibility: create single-item sale
            var items = new List<SaleItemData>
            {
                new SaleItemData
                {
                    ProductName = productName,
                    Unit = unit,
                    UnitPerSqm = unitPerSqm,
                    Quantity = quantity,
                    TotalAmount = totalAmount
                }
            };
            AddSaleWithItems(customerId, receiptNo, date, items);
        }

        public static int AddSaleWithItems(int customerId, string receiptNo, DateTime date, List<SaleItemData> items, string? note = null)
        {
            if (items == null || items.Count == 0)
                throw new ArgumentException("En az bir ürün gereklidir.");

            using var con = Open();
            using var tx = con.BeginTransaction();
            try
            {
                // Calculate total amount
                double totalAmount = items.Sum(i => i.TotalAmount);
                
                // Get first product info for legacy Sales table fields
                var firstItem = items[0];
                
                // Insert Sales header
                int saleId;
                using (var cmd = new SQLiteCommand(@"
INSERT INTO Sales(CustomerId,ReceiptNo,ProductName,Unit,UnitPerSqm,Quantity,Price,OrderDate,TotalAmount,Note)
VALUES(@c,@r,@p,@u,@ups,@q,@price,@d,@t,@note); SELECT last_insert_rowid();", con, tx))
                {
                    cmd.Parameters.AddWithValue("@c", customerId);
                    cmd.Parameters.AddWithValue("@r", receiptNo);
                    cmd.Parameters.AddWithValue("@p", firstItem.ProductName);
                    cmd.Parameters.AddWithValue("@u", firstItem.Unit);
                    cmd.Parameters.AddWithValue("@ups", (object?)firstItem.UnitPerSqm ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@q", firstItem.Quantity);
                    cmd.Parameters.AddWithValue("@price", 0);
                    cmd.Parameters.AddWithValue("@d", date.ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@t", totalAmount);
                    cmd.Parameters.AddWithValue("@note", string.IsNullOrWhiteSpace(note) ? DBNull.Value : (object)note);
                    var idObj = cmd.ExecuteScalar();
                    saleId = Convert.ToInt32(Convert.ToInt64(idObj));
                }

                // Insert SaleItems
                foreach (var item in items)
                {
                    using (var cmd = new SQLiteCommand(@"
INSERT INTO SaleItems(SaleId,ProductName,Unit,UnitPerSqm,Quantity,Price,TotalAmount)
VALUES(@sid,@p,@u,@ups,@q,@price,@t);", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@sid", saleId);
                        cmd.Parameters.AddWithValue("@p", item.ProductName);
                        cmd.Parameters.AddWithValue("@u", item.Unit);
                        cmd.Parameters.AddWithValue("@ups", (object?)item.UnitPerSqm ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@q", item.Quantity);
                        cmd.Parameters.AddWithValue("@price", item.TotalAmount / item.Quantity); // Calculate price per unit
                        cmd.Parameters.AddWithValue("@t", item.TotalAmount);
                        cmd.ExecuteNonQuery();
                    }

                    // Ensure product exists
                    using (var ensure = new SQLiteCommand(@"
INSERT INTO Products(Name, DefaultUnit, DefaultUnitPerSqm, IsActive)
SELECT @p, @u, @ups, 1
WHERE NOT EXISTS(SELECT 1 FROM Products WHERE LOWER(Name)=LOWER(@p));", con, tx))
                    {
                        ensure.Parameters.AddWithValue("@p", (item.ProductName ?? "").Trim());
                        ensure.Parameters.AddWithValue("@u", (item.Unit ?? "pcs").Trim());
                        ensure.Parameters.AddWithValue("@ups", (object?)item.UnitPerSqm ?? DBNull.Value);
                        ensure.ExecuteNonQuery();
                    }
                }

                tx.Commit();
                return saleId;
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public static void UpdateSaleWithItems(int saleId, int customerId, string receiptNo, DateTime date, List<SaleItemData> items, string? note = null)
        {
            if (items == null || items.Count == 0)
                throw new ArgumentException("En az bir ürün gereklidir.");

            using var con = Open();
            using var tx = con.BeginTransaction();
            try
            {
                // Calculate total amount
                double totalAmount = items.Sum(i => i.TotalAmount);
                
                // Get first product info for legacy Sales table fields
                var firstItem = items[0];
                
                // Update Sales header
                using (var cmd = new SQLiteCommand(@"
UPDATE Sales 
SET CustomerId=@c, ReceiptNo=@r, ProductName=@p, Unit=@u, UnitPerSqm=@ups, 
    Quantity=@q, Price=@price, OrderDate=@d, TotalAmount=@t, Note=@note
WHERE Id=@saleId;", con, tx))
                {
                    cmd.Parameters.AddWithValue("@saleId", saleId);
                    cmd.Parameters.AddWithValue("@c", customerId);
                    cmd.Parameters.AddWithValue("@r", receiptNo);
                    cmd.Parameters.AddWithValue("@p", firstItem.ProductName);
                    cmd.Parameters.AddWithValue("@u", firstItem.Unit);
                    cmd.Parameters.AddWithValue("@ups", (object?)firstItem.UnitPerSqm ?? DBNull.Value);
                    cmd.Parameters.AddWithValue("@q", firstItem.Quantity);
                    cmd.Parameters.AddWithValue("@price", 0);
                    cmd.Parameters.AddWithValue("@d", date.ToString("yyyy-MM-dd"));
                    cmd.Parameters.AddWithValue("@t", totalAmount);
                    cmd.Parameters.AddWithValue("@note", string.IsNullOrWhiteSpace(note) ? DBNull.Value : (object)note);
                    cmd.ExecuteNonQuery();
                }

                // 1. Eski SaleItems ve teslimat eşleştirmesini kaydet (oldSaleItemId -> ProductName)
                var oldItemMap = new Dictionary<int, string>();
                using (var cmd = new SQLiteCommand("SELECT Id, ProductName FROM SaleItems WHERE SaleId=@sid", con, tx))
                {
                    cmd.Parameters.AddWithValue("@sid", saleId);
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                        oldItemMap[Convert.ToInt32(r["Id"])] = Convert.ToString(r["ProductName"]) ?? "";
                }

                // 2. Teslimatları ürün adına göre grupla (deliveryId -> ProductName)
                var deliveryProductMap = new Dictionary<int, string>();
                using (var cmd = new SQLiteCommand("SELECT Id, SaleItemId FROM Deliveries WHERE SaleId=@sid AND SaleItemId IS NOT NULL", con, tx))
                {
                    cmd.Parameters.AddWithValue("@sid", saleId);
                    using var r = cmd.ExecuteReader();
                    while (r.Read())
                    {
                        var deliveryId = Convert.ToInt32(r["Id"]);
                        var oldSaleItemId = Convert.ToInt32(r["SaleItemId"]);
                        if (oldItemMap.TryGetValue(oldSaleItemId, out var productName))
                            deliveryProductMap[deliveryId] = productName;
                    }
                }

                // 3. Delete old SaleItems
                using (var cmd = new SQLiteCommand("DELETE FROM SaleItems WHERE SaleId=@sid;", con, tx))
                {
                    cmd.Parameters.AddWithValue("@sid", saleId);
                    cmd.ExecuteNonQuery();
                }

                // 4. Insert new SaleItems ve yeni ID'leri kaydet (ProductName -> newSaleItemId)
                var newItemMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                foreach (var item in items)
                {
                    using (var cmd = new SQLiteCommand(@"
INSERT INTO SaleItems(SaleId,ProductName,Unit,UnitPerSqm,Quantity,Price,TotalAmount)
VALUES(@sid,@p,@u,@ups,@q,@price,@t);
SELECT last_insert_rowid();", con, tx))
                    {
                        cmd.Parameters.AddWithValue("@sid", saleId);
                        cmd.Parameters.AddWithValue("@p", item.ProductName);
                        cmd.Parameters.AddWithValue("@u", item.Unit);
                        cmd.Parameters.AddWithValue("@ups", (object?)item.UnitPerSqm ?? DBNull.Value);
                        cmd.Parameters.AddWithValue("@q", item.Quantity);
                        cmd.Parameters.AddWithValue("@price", item.TotalAmount / item.Quantity); // Calculate price per unit
                        cmd.Parameters.AddWithValue("@t", item.TotalAmount);
                        var newId = Convert.ToInt32(cmd.ExecuteScalar());
                        newItemMap[item.ProductName] = newId;
                    }

                    // Ensure product exists
                    using (var ensure = new SQLiteCommand(@"
INSERT INTO Products(Name, DefaultUnit, DefaultUnitPerSqm, IsActive)
SELECT @p, @u, @ups, 1
WHERE NOT EXISTS(SELECT 1 FROM Products WHERE LOWER(Name)=LOWER(@p));", con, tx))
                    {
                        ensure.Parameters.AddWithValue("@p", (item.ProductName ?? "").Trim());
                        ensure.Parameters.AddWithValue("@u", (item.Unit ?? "pcs").Trim());
                        ensure.Parameters.AddWithValue("@ups", (object?)item.UnitPerSqm ?? DBNull.Value);
                        ensure.ExecuteNonQuery();
                    }
                }

                // 5. Teslimatların SaleItemId'lerini yeni ID'lerle güncelle
                foreach (var kvp in deliveryProductMap)
                {
                    var deliveryId = kvp.Key;
                    var productName = kvp.Value;
                    
                    if (newItemMap.TryGetValue(productName, out var newSaleItemId))
                    {
                        // Aynı ürün hala siparişte var, yeni ID ile güncelle
                        using var cmd = new SQLiteCommand("UPDATE Deliveries SET SaleItemId=@newId WHERE Id=@delId", con, tx);
                        cmd.Parameters.AddWithValue("@newId", newSaleItemId);
                        cmd.Parameters.AddWithValue("@delId", deliveryId);
                        cmd.ExecuteNonQuery();
                    }
                    else
                    {
                        // Ürün artık siparişte yok, SaleItemId'yi null yap (teslimat korunur ama ürün bağlantısı kesilir)
                        using var cmd = new SQLiteCommand("UPDATE Deliveries SET SaleItemId=NULL WHERE Id=@delId", con, tx);
                        cmd.Parameters.AddWithValue("@delId", deliveryId);
                        cmd.ExecuteNonQuery();
                    }
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        public class SaleItemRow
        {
            public int Id { get; set; }
            public int SaleId { get; set; }
            public string ProductName { get; set; } = "";
            public string Unit { get; set; } = "";
            public double? UnitPerSqm { get; set; }
            public double Quantity { get; set; }
            public double Price { get; set; }
            public double TotalAmount { get; set; }
            public double DeliveredQuantity { get; set; }
            public double RemainingQuantity { get; set; }
            public string DeliveredQuantityDisplay { get; set; } = "";
            public string RemainingQuantityDisplay { get; set; } = "";
        }

        public class SaleItemData
        {
            public string ProductName { get; set; } = "";
            public string Unit { get; set; } = "";
            public double? UnitPerSqm { get; set; }
            public double Quantity { get; set; }
            public double TotalAmount { get; set; }
        }

        public enum DeliveryStatus { None, Partial, Complete, Over }
        public enum PaymentStatus { None, Partial, Complete, Over }

        public class SaleRow
        {
            public int SaleId { get; set; }
            public string ReceiptNo { get; set; } = "";
            public string CustomerName { get; set; } = "";
            public string Phone { get; set; } = "";
            public string ProductName { get; set; } = ""; // Legacy: first product name for backward compatibility
            public double Quantity { get; set; } // Legacy: total quantity
            public string Unit { get; set; } = ""; // Legacy: first product unit
            public double TotalAmount { get; set; }
            public double RemainingBalance { get; set; }
            public double RemainingDelivery { get; set; }
            public string OrderDate { get; set; } = "";
            public List<SaleItemRow> Items { get; set; } = new List<SaleItemRow>();
            
            // Yeni özellikler
            public string ProductsJoined { get; set; } = ""; // Virgülle birleştirilmiş ürün adları
            public DeliveryStatus DeliveryStatus { get; set; }
            public PaymentStatus PaymentStatus { get; set; }
            public double TotalDelivered { get; set; }
            public double TotalPaid { get; set; }
            public string Note { get; set; } = ""; // Sipariş notu
        }

        public static List<SaleRow> GetSales(string q)
        {
            var list = new List<SaleRow>();
            using var con = Open();
            
            // Get sales with aggregated info from SaleItems if available
            using var cmd = new SQLiteCommand(@"
SELECT 
    s.Id AS SaleId, 
    s.ReceiptNo, 
    s.OrderDate,
    s.Note,
    c.Name AS CustomerName, 
    IFNULL(c.Phone,'') AS Phone,
    COALESCE(s.TotalAmount, IFNULL(s.Price,0)*IFNULL(s.Quantity,0)) AS TotalAmount,
    (COALESCE(s.TotalAmount, IFNULL(s.Price,0)*IFNULL(s.Quantity,0))
        - IFNULL((SELECT SUM(p.Amount) FROM Payments p WHERE p.SaleId=s.Id),0)) AS RemainingBalance,
    -- Legacy fields for backward compatibility
    s.ProductName,
    s.Quantity,
    s.Unit,
    -- SaleItems totals if available
    (SELECT SUM(si.TotalAmount) FROM SaleItems si WHERE si.SaleId=s.Id) AS ItemsTotalAmount,
    (SELECT SUM(si.Quantity) FROM SaleItems si WHERE si.SaleId=s.Id) AS ItemsTotalQuantity,
    (SELECT si.ProductName FROM SaleItems si WHERE si.SaleId=s.Id LIMIT 1) AS FirstItemProductName,
    (SELECT si.Unit FROM SaleItems si WHERE si.SaleId=s.Id LIMIT 1) AS FirstItemUnit,
    (SELECT SUM(si.Quantity) - IFNULL((SELECT SUM(d.DeliveredQty) FROM Deliveries d WHERE d.SaleId=s.Id),0) 
     FROM SaleItems si WHERE si.SaleId=s.Id) AS ItemsRemainingDelivery
FROM Sales s
LEFT JOIN Customers c ON c.Id=s.CustomerId
WHERE (@q='') OR (c.Name LIKE @like OR s.ReceiptNo LIKE @like OR c.Phone LIKE @like 
    OR EXISTS(SELECT 1 FROM SaleItems si WHERE si.SaleId=s.Id AND si.ProductName LIKE @like))
ORDER BY s.Id DESC;", con);
            var like = "%" + (q ?? "").Trim() + "%";
            cmd.Parameters.AddWithValue("@q", (q ?? "").Trim());
            cmd.Parameters.AddWithValue("@like", like);
            
            var saleDict = new Dictionary<int, SaleRow>();
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var saleId = Convert.ToInt32(r["SaleId"]);
                var itemsTotalAmount = r["ItemsTotalAmount"] is DBNull ? (double?)null : Convert.ToDouble(r["ItemsTotalAmount"]);
                var itemsTotalQuantity = r["ItemsTotalQuantity"] is DBNull ? (double?)null : Convert.ToDouble(r["ItemsTotalQuantity"]);
                
                var row = new SaleRow
                {
                    SaleId = saleId,
                    ReceiptNo = Convert.ToString(r["ReceiptNo"]) ?? "",
                    OrderDate = Convert.ToString(r["OrderDate"]) ?? "",
                    Note = r["Note"] is DBNull ? "" : (Convert.ToString(r["Note"]) ?? ""),
                    CustomerName = Convert.ToString(r["CustomerName"]) ?? "",
                    Phone = FormatPhoneNumber(Convert.ToString(r["Phone"]) ?? ""),
                    TotalAmount = itemsTotalAmount ?? Convert.ToDouble(r["TotalAmount"]),
                    RemainingBalance = Convert.ToDouble(r["RemainingBalance"]),
                    ProductName = r["FirstItemProductName"] is DBNull 
                        ? (Convert.ToString(r["ProductName"]) ?? "") 
                        : (Convert.ToString(r["FirstItemProductName"]) ?? ""),
                    Quantity = itemsTotalQuantity ?? Convert.ToDouble(r["Quantity"]),
                    Unit = r["FirstItemUnit"] is DBNull 
                        ? (Convert.ToString(r["Unit"]) ?? "") 
                        : (Convert.ToString(r["FirstItemUnit"]) ?? ""),
                    RemainingDelivery = r["ItemsRemainingDelivery"] is DBNull
                        ? Convert.ToDouble(r["RemainingDelivery"])
                        : Convert.ToDouble(r["ItemsRemainingDelivery"])
                };
                
                saleDict[saleId] = row;
                list.Add(row);
            }
            
            // Load SaleItems for each sale
            if (saleDict.Count > 0)
            {
                var saleIds = saleDict.Keys.ToList();
                var placeholders = string.Join(",", saleIds.Select((_, i) => $"@id{i}"));
                using var itemsCmd = new SQLiteCommand($@"
SELECT Id, SaleId, ProductName, Unit, UnitPerSqm, Quantity, Price, TotalAmount
FROM SaleItems
WHERE SaleId IN ({placeholders})
ORDER BY SaleId, Id;", con);
                for (int i = 0; i < saleIds.Count; i++)
                {
                    itemsCmd.Parameters.AddWithValue($"@id{i}", saleIds[i]);
                }
                using var itemsR = itemsCmd.ExecuteReader();
                while (itemsR.Read())
                {
                    var saleId = Convert.ToInt32(itemsR["SaleId"]);
                    if (saleDict.TryGetValue(saleId, out var saleRow))
                    {
                        saleRow.Items.Add(new SaleItemRow
                        {
                            Id = Convert.ToInt32(itemsR["Id"]),
                            SaleId = saleId,
                            ProductName = Convert.ToString(itemsR["ProductName"]) ?? "",
                            Unit = Convert.ToString(itemsR["Unit"]) ?? "",
                            UnitPerSqm = itemsR["UnitPerSqm"] is DBNull ? (double?)null : Convert.ToDouble(itemsR["UnitPerSqm"]),
                            Quantity = Convert.ToDouble(itemsR["Quantity"]),
                            Price = Convert.ToDouble(itemsR["Price"]),
                            TotalAmount = Convert.ToDouble(itemsR["TotalAmount"])
                        });
                    }
                }

                // Ürün adlarını birleştir ve durumları hesapla
                foreach (var saleRow in saleDict.Values)
                {
                    // Ürün adlarını virgülle birleştir
                    saleRow.ProductsJoined = string.Join(", ", saleRow.Items.Select(i => i.ProductName).Distinct());

                    // Her ürün için teslimat verilerini hesapla
                    var deliveries = GetDeliveries(saleRow.SaleId);
                    var itemDeliveries = deliveries.Where(d => d.SaleItemId.HasValue).ToList();
                    
                    foreach (var item in saleRow.Items)
                    {
                        var suffix = string.Equals(item.Unit, "sqm", StringComparison.OrdinalIgnoreCase) ? "m²" : "x";
                        
                        // Bu ürün için teslim edilen miktarı hesapla
                        var itemDeliveriesForProduct = itemDeliveries.Where(d => d.SaleItemId == item.Id).ToList();
                        var deliveredQty = itemDeliveriesForProduct.Sum(d => d.Qty);
                        var remainingQty = item.Quantity - deliveredQty;
                        
                        item.DeliveredQuantity = deliveredQty;
                        item.RemainingQuantity = remainingQty;
                        item.DeliveredQuantityDisplay = deliveredQty.ToString(System.Globalization.CultureInfo.InvariantCulture) + suffix;
                        item.RemainingQuantityDisplay = remainingQty.ToString(System.Globalization.CultureInfo.InvariantCulture) + suffix;
                    }

                    // Toplam ödenen miktarı hesapla
                    using var payCmd = new SQLiteCommand("SELECT IFNULL(SUM(Amount), 0) FROM Payments WHERE SaleId=@saleId", con);
                    payCmd.Parameters.AddWithValue("@saleId", saleRow.SaleId);
                    var totalPaidObj = payCmd.ExecuteScalar();
                    saleRow.TotalPaid = totalPaidObj is DBNull ? 0 : Convert.ToDouble(totalPaidObj);

                    // Ödeme durumunu hesapla
                    const double epsilon = 0.01;
                    if (Math.Abs(saleRow.RemainingBalance - saleRow.TotalAmount) < epsilon)
                        saleRow.PaymentStatus = PaymentStatus.None;
                    else if (saleRow.RemainingBalance < -epsilon)
                        saleRow.PaymentStatus = PaymentStatus.Over;
                    else if (Math.Abs(saleRow.RemainingBalance) < epsilon)
                        saleRow.PaymentStatus = PaymentStatus.Complete;
                    else
                        saleRow.PaymentStatus = PaymentStatus.Partial;

                    // Toplam teslim edilen miktarı hesapla (ürün bazlı)
                    double totalQuantity = saleRow.Items.Sum(i => i.Quantity);
                    
                    // Ürün bazlı teslimatlar (SaleItemId ile eşleşenler)
                    using var delCmd = new SQLiteCommand(@"
SELECT IFNULL(SUM(d.DeliveredQty), 0)
FROM Deliveries d
INNER JOIN SaleItems si ON si.Id = d.SaleItemId
WHERE d.SaleId=@saleId AND d.SaleItemId IS NOT NULL", con);
                    delCmd.Parameters.AddWithValue("@saleId", saleRow.SaleId);
                    var totalDeliveredObj = delCmd.ExecuteScalar();
                    saleRow.TotalDelivered = totalDeliveredObj is DBNull ? 0 : Convert.ToDouble(totalDeliveredObj);

                    // Eski teslimatlar (SaleItemId null) için de ekle
                    using var oldDelCmd = new SQLiteCommand("SELECT IFNULL(SUM(DeliveredQty), 0) FROM Deliveries WHERE SaleId=@saleId AND SaleItemId IS NULL", con);
                    oldDelCmd.Parameters.AddWithValue("@saleId", saleRow.SaleId);
                    var oldDelObj = oldDelCmd.ExecuteScalar();
                    if (oldDelObj != null && !(oldDelObj is DBNull))
                        saleRow.TotalDelivered += Convert.ToDouble(oldDelObj);

                    // Teslimat durumunu hesapla
                    // Önce ürün bazlı kontrol: Herhangi bir ürün için fazla teslimat varsa Over
                    bool hasOverDelivery = saleRow.Items.Any(item => item.RemainingQuantity < -epsilon);
                    
                    if (hasOverDelivery)
                    {
                        saleRow.DeliveryStatus = DeliveryStatus.Over;
                    }
                    else if (Math.Abs(saleRow.TotalDelivered) < epsilon)
                    {
                        saleRow.DeliveryStatus = DeliveryStatus.None;
                    }
                    else if (Math.Abs(saleRow.TotalDelivered - totalQuantity) < epsilon)
                    {
                        saleRow.DeliveryStatus = DeliveryStatus.Complete;
                    }
                    else
                    {
                        saleRow.DeliveryStatus = DeliveryStatus.Partial;
                    }
                }
            }
            
            return list;
        }

        public static List<SaleRow> GetSalesWithPendingPayments(
            string? fromDate = null,
            string? toDate = null,
            string? customerSearch = null,
            string? productSearch = null,
            double? minRemainingBalance = null,
            double? maxRemainingBalance = null)
        {
            var list = new List<SaleRow>();
            using var con = Open();
            
            // Tüm siparişleri al (GetSales mantığı)
            var allSales = GetSales(customerSearch ?? "");
            
            // Ödeme beklenen siparişleri filtrele
            var pendingSales = allSales.Where(s => 
                s.PaymentStatus == PaymentStatus.None || 
                s.PaymentStatus == PaymentStatus.Partial).ToList();
            
            // Tarih filtresi
            if (!string.IsNullOrWhiteSpace(fromDate))
            {
                pendingSales = pendingSales.Where(s => 
                    !string.IsNullOrWhiteSpace(s.OrderDate) && 
                    string.Compare(s.OrderDate, fromDate, StringComparison.Ordinal) >= 0).ToList();
            }
            
            if (!string.IsNullOrWhiteSpace(toDate))
            {
                pendingSales = pendingSales.Where(s => 
                    !string.IsNullOrWhiteSpace(s.OrderDate) && 
                    string.Compare(s.OrderDate, toDate, StringComparison.Ordinal) <= 0).ToList();
            }
            
            // Ürün filtresi
            if (!string.IsNullOrWhiteSpace(productSearch))
            {
                var productSearchLower = productSearch.Trim().ToLowerInvariant();
                pendingSales = pendingSales.Where(s => 
                    (!string.IsNullOrWhiteSpace(s.ProductsJoined) && 
                     s.ProductsJoined.ToLowerInvariant().Contains(productSearchLower)) ||
                    s.Items.Any(item => 
                        !string.IsNullOrWhiteSpace(item.ProductName) && 
                        item.ProductName.ToLowerInvariant().Contains(productSearchLower))).ToList();
            }
            
            // Kalan tutar filtresi
            if (minRemainingBalance.HasValue)
            {
                pendingSales = pendingSales.Where(s => s.RemainingBalance >= minRemainingBalance.Value).ToList();
            }
            
            if (maxRemainingBalance.HasValue)
            {
                pendingSales = pendingSales.Where(s => s.RemainingBalance <= maxRemainingBalance.Value).ToList();
            }
            
            return pendingSales;
        }

        public static List<SaleRow> GetSalesWithPendingDeliveries(
            string? fromDate = null,
            string? toDate = null,
            string? customerSearch = null,
            string? productSearch = null,
            double? minRemainingQuantity = null,
            double? maxRemainingQuantity = null)
        {
            var list = new List<SaleRow>();
            using var con = Open();
            
            // Tüm siparişleri al (GetSales mantığı)
            var allSales = GetSales(customerSearch ?? "");
            
            // Teslimat beklenen siparişleri filtrele
            var pendingSales = allSales.Where(s => 
                s.DeliveryStatus == DeliveryStatus.None || 
                s.DeliveryStatus == DeliveryStatus.Partial).ToList();
            
            // Tarih filtresi
            if (!string.IsNullOrWhiteSpace(fromDate))
            {
                pendingSales = pendingSales.Where(s => 
                    !string.IsNullOrWhiteSpace(s.OrderDate) && 
                    string.Compare(s.OrderDate, fromDate, StringComparison.Ordinal) >= 0).ToList();
            }
            
            if (!string.IsNullOrWhiteSpace(toDate))
            {
                pendingSales = pendingSales.Where(s => 
                    !string.IsNullOrWhiteSpace(s.OrderDate) && 
                    string.Compare(s.OrderDate, toDate, StringComparison.Ordinal) <= 0).ToList();
            }
            
            // Ürün filtresi
            if (!string.IsNullOrWhiteSpace(productSearch))
            {
                var productSearchLower = productSearch.Trim().ToLowerInvariant();
                pendingSales = pendingSales.Where(s => 
                    (!string.IsNullOrWhiteSpace(s.ProductsJoined) && 
                     s.ProductsJoined.ToLowerInvariant().Contains(productSearchLower)) ||
                    s.Items.Any(item => 
                        !string.IsNullOrWhiteSpace(item.ProductName) && 
                        item.ProductName.ToLowerInvariant().Contains(productSearchLower))).ToList();
            }
            
            // Kalan miktar filtresi (Items içindeki RemainingQuantity değerlerine göre)
            if (minRemainingQuantity.HasValue)
            {
                pendingSales = pendingSales.Where(s => 
                    s.Items.Any(item => item.RemainingQuantity >= minRemainingQuantity.Value)).ToList();
            }
            
            if (maxRemainingQuantity.HasValue)
            {
                pendingSales = pendingSales.Where(s => 
                    s.Items.Any(item => item.RemainingQuantity <= maxRemainingQuantity.Value)).ToList();
            }
            
            return pendingSales;
        }

        // ---------------- Payments ----------------
        public static void AddPayment(int saleId, double amount, DateTime date) => AddPaymentWithMethod(saleId, amount, date, "cash");
        public static void AddPaymentWithMethod(int saleId, double amount, DateTime date, string method)
        {
            var m = (method ?? "cash").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(m)) m = "cash";

            using var con = Open();
            using var cmd = new SQLiteCommand(
                "INSERT INTO Payments(SaleId,Amount,PaymentDate,PaymentMethod) VALUES(@s,@a,@d,@m);",
                con);
            cmd.Parameters.AddWithValue("@s", saleId);
            cmd.Parameters.AddWithValue("@a", amount);
            cmd.Parameters.AddWithValue("@d", date.ToString("yyyy-MM-dd"));
            cmd.Parameters.AddWithValue("@m", m);
            cmd.ExecuteNonQuery();
        }

        public static void DeletePayment(int id)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("DELETE FROM Payments WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }
        public static List<(int Id, double Amount, string Date)> GetPayments(int saleId)
        {
            var list = new List<(int, double, string)>();
            using var con = Open();
            using var cmd = new SQLiteCommand("SELECT Id,Amount,strftime('%d.%m.%Y',PaymentDate) AS PaymentDate FROM Payments WHERE SaleId=@s ORDER BY Id DESC;", con);
            cmd.Parameters.AddWithValue("@s", saleId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add((Convert.ToInt32(r["Id"]), Convert.ToDouble(r["Amount"]), Convert.ToString(r["PaymentDate"]) ?? ""));
            return list;
        }
        // Ödemeleri YÖNTEM ile birlikte döndürür.
        // Var olan GetPayments() duruyor; başka yerleri bozmaz.
        public static System.Collections.Generic.List<(int Id, double Amount, string Method, string Date)>
            GetPaymentsWithMethod(int saleId)
        {
            var list = new System.Collections.Generic.List<(int, double, string, string)>();
            using var con = Open();   // mevcut Open() metodun
            using var cmd = new SQLiteCommand(@"
        SELECT Id,
               Amount,
               LOWER(COALESCE(PaymentMethod,'cash')) AS Method,
               strftime('%d.%m.%Y', PaymentDate)     AS PaymentDate
        FROM Payments
        WHERE SaleId=@s
        ORDER BY Id DESC;", con);
            cmd.Parameters.AddWithValue("@s", saleId);

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add((
                    Convert.ToInt32(r["Id"]),
                    Convert.ToDouble(r["Amount"]),
                    Convert.ToString(r["Method"]) ?? "cash",
                    Convert.ToString(r["PaymentDate"]) ?? ""
                ));
            }
            return list;
        }

        // ---------------- Deliveries ----------------
        public static void AddDelivery(int saleId, double deliveredQty, DateTime date, int? saleItemId = null)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("INSERT INTO Deliveries(SaleId,DeliveredQty,DeliveryDate,SaleItemId) VALUES(@s,@q,@d,@itemId);", con);
            cmd.Parameters.AddWithValue("@s", saleId);
            cmd.Parameters.AddWithValue("@q", deliveredQty);
            cmd.Parameters.AddWithValue("@d", date.ToString("yyyy-MM-dd"));
            cmd.Parameters.AddWithValue("@itemId", saleItemId.HasValue ? (object)saleItemId.Value : DBNull.Value);
            cmd.ExecuteNonQuery();
        }
        public static void DeleteDelivery(int id)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("DELETE FROM Deliveries WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }
        public static List<(int Id, double Qty, string Date, int? SaleItemId, string ProductName)> GetDeliveries(int saleId)
        {
            var list = new List<(int, double, string, int?, string)>();
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
SELECT d.Id, d.DeliveredQty, strftime('%d.%m.%Y', d.DeliveryDate) AS DeliveryDate, 
       d.SaleItemId, COALESCE(si.ProductName, '') AS ProductName
FROM Deliveries d
LEFT JOIN SaleItems si ON si.Id = d.SaleItemId
WHERE d.SaleId=@s 
ORDER BY d.Id DESC;", con);
            cmd.Parameters.AddWithValue("@s", saleId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var saleItemId = r["SaleItemId"] is DBNull ? (int?)null : Convert.ToInt32(r["SaleItemId"]);
                var productName = Convert.ToString(r["ProductName"]) ?? "";
                list.Add((
                    Convert.ToInt32(r["Id"]), 
                    Convert.ToDouble(r["DeliveredQty"]), 
                    Convert.ToString(r["DeliveryDate"]) ?? "",
                    saleItemId,
                    productName
                ));
            }
            return list;
        }

        // ---------------- Sale Details ----------------
        public static List<SaleItemRow> GetSaleItems(int saleId)
        {
            var list = new List<SaleItemRow>();
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
SELECT Id, SaleId, ProductName, Unit, UnitPerSqm, Quantity, Price, TotalAmount
FROM SaleItems
WHERE SaleId=@saleId
ORDER BY Id;", con);
            cmd.Parameters.AddWithValue("@saleId", saleId);
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new SaleItemRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    SaleId = saleId,
                    ProductName = Convert.ToString(r["ProductName"]) ?? "",
                    Unit = Convert.ToString(r["Unit"]) ?? "",
                    UnitPerSqm = r["UnitPerSqm"] is DBNull ? (double?)null : Convert.ToDouble(r["UnitPerSqm"]),
                    Quantity = Convert.ToDouble(r["Quantity"]),
                    Price = Convert.ToDouble(r["Price"]),
                    TotalAmount = Convert.ToDouble(r["TotalAmount"])
                });
            }
            return list;
        }

        public static (string ReceiptNo, string CustomerName, string Phone, string OrderDate, double TotalAmount, string Note)? GetSaleInfo(int saleId)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
SELECT s.ReceiptNo, c.Name AS CustomerName, IFNULL(c.Phone,'') AS Phone, s.OrderDate,
       COALESCE(s.TotalAmount, IFNULL(s.Price,0)*IFNULL(s.Quantity,0)) AS TotalAmount,
       IFNULL(s.Note,'') AS Note
FROM Sales s
LEFT JOIN Customers c ON c.Id=s.CustomerId
WHERE s.Id=@saleId;", con);
            cmd.Parameters.AddWithValue("@saleId", saleId);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                return (
                    Convert.ToString(r["ReceiptNo"]) ?? "",
                    Convert.ToString(r["CustomerName"]) ?? "",
                    FormatPhoneNumber(Convert.ToString(r["Phone"]) ?? ""),
                    Convert.ToString(r["OrderDate"]) ?? "",
                    Convert.ToDouble(r["TotalAmount"]),
                    Convert.ToString(r["Note"]) ?? ""
                );
            }
            return null;
        }

        // ---------------- Products ----------------
        public class ProductRow
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public string DefaultUnit { get; set; } = "pcs"; // pcs|sqm
            public double? DefaultUnitPerSqm { get; set; }
            public bool IsActive { get; set; } = true;
        }

        public static bool ProductNameExists(string name, int? excludeId = null)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand(excludeId.HasValue
                ? "SELECT 1 FROM Products WHERE LOWER(Name)=LOWER(@n) AND Id<>@id LIMIT 1;"
                : "SELECT 1 FROM Products WHERE LOWER(Name)=LOWER(@n) LIMIT 1;", con);
            cmd.Parameters.AddWithValue("@n", (name ?? "").Trim());
            if (excludeId.HasValue) cmd.Parameters.AddWithValue("@id", excludeId.Value);
            var r = cmd.ExecuteScalar();
            return r != null;
        }

        public static int AddProduct(ProductRow p)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("INSERT INTO Products(Name,DefaultUnit,DefaultUnitPerSqm,IsActive) VALUES(@n,@u,@ups,@a); SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@n", p.Name.Trim());
            cmd.Parameters.AddWithValue("@u", p.DefaultUnit.Trim());
            cmd.Parameters.AddWithValue("@ups", (object?)p.DefaultUnitPerSqm ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@a", p.IsActive ? 1 : 0);
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }

        public static void UpdateProduct(ProductRow p)
        {
            using var con = Open();
            using var tx = con.BeginTransaction();

            // 1) Eski ismi al
            string oldName = "";
            using (var getCmd = new SQLiteCommand("SELECT Name FROM Products WHERE Id=@id;", con, tx))
            {
                getCmd.Parameters.AddWithValue("@id", p.Id);
                var obj = getCmd.ExecuteScalar();
                oldName = obj == null || obj is DBNull ? "" : Convert.ToString(obj) ?? "";
            }

            // 2) Ürünü güncelle
            using (var cmd = new SQLiteCommand("UPDATE Products SET Name=@n, DefaultUnit=@u, DefaultUnitPerSqm=@ups, IsActive=@a WHERE Id=@id;", con, tx))
            {
                cmd.Parameters.AddWithValue("@id", p.Id);
                cmd.Parameters.AddWithValue("@n", (p.Name ?? "").Trim());
                cmd.Parameters.AddWithValue("@u", (p.DefaultUnit ?? "pcs").Trim());
                cmd.Parameters.AddWithValue("@ups", (object?)p.DefaultUnitPerSqm ?? DBNull.Value);
                cmd.Parameters.AddWithValue("@a", p.IsActive ? 1 : 0);
                cmd.ExecuteNonQuery();
            }

            // 3) İsim değiştiyse Sales.ProductName'i senkronla
            if (!string.IsNullOrWhiteSpace(oldName) &&
                !string.Equals(oldName, p.Name ?? "", StringComparison.Ordinal))
            {
                using (var upSales = new SQLiteCommand("UPDATE Sales SET ProductName=@n WHERE ProductName=@oldn;", con, tx))
                {
                    upSales.Parameters.AddWithValue("@n", (p.Name ?? "").Trim());
                    upSales.Parameters.AddWithValue("@oldn", oldName);
                    upSales.ExecuteNonQuery();
                }
            }

            tx.Commit();
        }

        public static void SetProductActive(int id, bool isActive)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("UPDATE Products SET IsActive=@a WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@a", isActive ? 1 : 0);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }

        public static List<ProductRow> GetProducts(string? search, bool onlyActive)
        {
            using var con = Open();
            var where = "1=1";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND Name LIKE @q";
            if (onlyActive) where += " AND IsActive=1";
            var sql = $"SELECT Id,Name,DefaultUnit,DefaultUnitPerSqm,IsActive FROM Products WHERE {where} ORDER BY Name COLLATE NOCASE;";
            using var cmd = new SQLiteCommand(sql, con);
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");

            var list = new List<ProductRow>();
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new ProductRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    Name = Convert.ToString(r["Name"]) ?? "",
                    DefaultUnit = Convert.ToString(r["DefaultUnit"]) ?? "pcs",
                    DefaultUnitPerSqm = r["DefaultUnitPerSqm"] is DBNull ? (double?)null : Convert.ToDouble(r["DefaultUnitPerSqm"]),
                    IsActive = Convert.ToInt32(r["IsActive"]) == 1
                });
            }
            return list;
        }

        public static List<ProductRow> GetActiveProducts() => GetProducts(null, true);

        // ---- ÜRÜN KALICI SİL (kullanımda değilse) ----
        // ---- ÜRÜN KALICI SİL (kullanımda DEĞİLSE) ----
        public static bool TryDeleteProductPermanent(int productId, out string reason)
        {
            reason = "";
            using var con = Open();
            using var tx = con.BeginTransaction();

            // Ürün bilgisi
            string? name = null;
            using (var get = new SQLiteCommand("SELECT Name FROM Products WHERE Id=@id;", con, tx))
            {
                get.Parameters.AddWithValue("@id", productId);
                var o = get.ExecuteScalar();
                if (o == null || o == DBNull.Value)
                {
                    reason = "Ürün bulunamadı.";
                    return false;
                }
                name = Convert.ToString(o);
            }
            var nameLower = (name ?? "").Trim().ToLowerInvariant();

            // 1) Doğrudan ID ile kullanılan tablolar
            //   Bilinenler: StockIns(ProductId)
            using (var chk = new SQLiteCommand("SELECT 1 FROM StockIns WHERE ProductId=@id LIMIT 1;", con, tx))
            {
                chk.Parameters.AddWithValue("@id", productId);
                using var r = chk.ExecuteReader();
                if (r.Read()) { reason = "Ürün stok girişlerinde kullanılıyor (StockIns)."; tx.Rollback(); return false; }
            }

            // 2) İSİM ile referans: Sales(ProductName) — asıl kaçan nokta buydu
            using (var chk = new SQLiteCommand("SELECT 1 FROM Sales WHERE LOWER(ProductName)=@n LIMIT 1;", con, tx))
            {
                chk.Parameters.AddWithValue("@n", nameLower);
                using var r = chk.ExecuteReader();
                if (r.Read()) { reason = "Ürün satış kayıtlarında kullanılıyor (Sales.ProductName)."; tx.Rollback(); return false; }
            }

            // 3) (Opsiyonel) Dinamik tarama: ProductId/ProductID kolonlu başka tablolar varsa yakala
            using (var tcmd = new SQLiteCommand("SELECT name FROM sqlite_master WHERE type='table' AND name NOT LIKE 'sqlite_%';", con, tx))
            using (var tr = tcmd.ExecuteReader())
            {
                while (tr.Read())
                {
                    var tn = Convert.ToString(tr["name"]) ?? "";
                    if (tn.Equals("Products", StringComparison.OrdinalIgnoreCase) ||
                        tn.Equals("StockIns", StringComparison.OrdinalIgnoreCase)) continue; // zaten kontrol edildi

                    using var icmd = new SQLiteCommand($"PRAGMA table_info([{tn}]);", con, tx);
                    using var ir = icmd.ExecuteReader();
                    string? pidCol = null;
                    while (ir.Read())
                    {
                        var cn = Convert.ToString(ir["name"]) ?? "";
                        if (cn.Equals("ProductId", StringComparison.OrdinalIgnoreCase) ||
                            cn.Equals("ProductID", StringComparison.OrdinalIgnoreCase))
                        { pidCol = cn; break; }
                    }
                    if (pidCol != null)
                    {
                        using var chk2 = new SQLiteCommand($"SELECT 1 FROM [{tn}] WHERE [{pidCol}]=@id LIMIT 1;", con, tx);
                        chk2.Parameters.AddWithValue("@id", productId);
                        using var r2 = chk2.ExecuteReader();
                        if (r2.Read())
                        {
                            reason = $"Ürün {tn} tablosunda kullanılıyor.";
                            tx.Rollback();
                            return false;
                        }
                    }
                }
            }

            // Kullanım yok -> sil
            using (var del = new SQLiteCommand("DELETE FROM Products WHERE Id=@id;", con, tx))
            {
                del.Parameters.AddWithValue("@id", productId);
                del.ExecuteNonQuery();
            }

            tx.Commit();
            return true;
        }


        // ---------------- Inventory ----------------
        public class StockInRow
        {
            public int Id { get; set; }
            public int ProductId { get; set; }
            public string ProductName { get; set; } = "";
            public string Unit { get; set; } = "pcs";
            public double Quantity { get; set; }
            public string StockDate { get; set; } = "";
            public string? Note { get; set; }
        }

        public class InventoryRow
        {
            public int ProductId { get; set; }
            public string ProductName { get; set; } = "";
            public string Unit { get; set; } = "pcs";
            public double TotalIn { get; set; }          // +
            public double TotalOut { get; set; }         // -
            public double InStock => TotalIn - TotalOut; // elde
        }

        public static int AddStockIn(int productId, double quantity, DateTime date, string? note = null)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("INSERT INTO StockIns(ProductId,Quantity,StockDate,Note) VALUES(@p,@q,@d,@n); SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@p", productId);
            cmd.Parameters.AddWithValue("@q", quantity);
            cmd.Parameters.AddWithValue("@d", date.ToString("yyyy-MM-dd"));
            cmd.Parameters.AddWithValue("@n", (object?)note ?? DBNull.Value);
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }

        public static void UpdateStockIn(int id, int productId, double quantity, DateTime date, string? note)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("UPDATE StockIns SET ProductId=@p, Quantity=@q, StockDate=@d, Note=@n WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@p", productId);
            cmd.Parameters.AddWithValue("@q", quantity);
            cmd.Parameters.AddWithValue("@d", date.ToString("yyyy-MM-dd"));
            cmd.Parameters.AddWithValue("@n", (object?)note ?? DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        public static void DeleteStockIn(int id)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("DELETE FROM StockIns WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }

        public static StockInRow? GetStockInById(int id)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
SELECT si.Id, si.ProductId, p.Name AS ProductName, p.DefaultUnit AS Unit, si.Quantity, si.StockDate, si.Note
FROM StockIns si
JOIN Products p ON p.Id=si.ProductId
WHERE si.Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            using var r = cmd.ExecuteReader();
            if (r.Read())
            {
                return new StockInRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    ProductId = Convert.ToInt32(r["ProductId"]),
                    ProductName = Convert.ToString(r["ProductName"]) ?? "",
                    Unit = Convert.ToString(r["Unit"]) ?? "pcs",
                    Quantity = Convert.ToDouble(r["Quantity"]),
                    StockDate = Convert.ToString(r["StockDate"]) ?? "",
                    Note = r["Note"] is DBNull ? null : Convert.ToString(r["Note"])
                };
            }
            return null;
        }

        public static List<StockInRow> GetStockInHistory(string? search = null)
        {
            var list = new List<StockInRow>();
            using var con = Open();
            var where = "1=1";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND (p.Name LIKE @q OR IFNULL(si.Note,'') LIKE @q)";
            using var cmd = new SQLiteCommand($@"
SELECT si.Id, si.ProductId, p.Name AS ProductName, p.DefaultUnit AS Unit, si.Quantity, si.StockDate, si.Note
FROM StockIns si
JOIN Products p ON p.Id=si.ProductId
WHERE {where}
ORDER BY si.StockDate DESC, si.Id DESC;", con);
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new StockInRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    ProductId = Convert.ToInt32(r["ProductId"]),
                    ProductName = Convert.ToString(r["ProductName"]) ?? "",
                    Unit = Convert.ToString(r["Unit"]) ?? "pcs",
                    Quantity = Convert.ToDouble(r["Quantity"]),
                    StockDate = Convert.ToString(r["StockDate"]) ?? "",
                    Note = r["Note"] is DBNull ? null : Convert.ToString(r["Note"])
                });
            }
            return list;
        }

        public static List<InventoryRow> GetInventory(string? q = null, bool onlyActive = true)
        {
            var list = new List<InventoryRow>();
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
SELECT 
    p.Id AS ProductId,
    p.Name AS ProductName,
    p.DefaultUnit AS Unit,
    IFNULL((SELECT SUM(si.Quantity) FROM StockIns si WHERE si.ProductId = p.Id), 0) AS TotalIn,
    IFNULL((
        SELECT SUM(d.DeliveredQty)
        FROM Deliveries d
        JOIN Sales s2 ON s2.Id = d.SaleId
        WHERE LOWER(s2.ProductName) = LOWER(p.Name)
    ), 0) AS TotalOut
FROM Products p
WHERE (@active = 0 OR p.IsActive = 1)
  AND (@q = '' OR p.Name LIKE @like)
ORDER BY p.Name;", con);

            cmd.Parameters.AddWithValue("@active", onlyActive ? 1 : 0);
            var qq = (q ?? "").Trim();
            cmd.Parameters.AddWithValue("@q", qq);
            cmd.Parameters.AddWithValue("@like", "%" + qq + "%");

            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new InventoryRow
                {
                    ProductId = Convert.ToInt32(r["ProductId"]),
                    ProductName = Convert.ToString(r["ProductName"]) ?? "",
                    Unit = Convert.ToString(r["Unit"]) ?? "pcs",
                    TotalIn = Convert.ToDouble(r["TotalIn"]),
                    TotalOut = Convert.ToDouble(r["TotalOut"])
                });
            }
            return list;
        }

        // ---------------- Suppliers ----------------
        public sealed class SupplierRow
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
        }

        public static List<SupplierRow> GetSuppliers(string? search = null)
        {
            var list = new List<SupplierRow>();
            using var con = Open();
            var where = "1=1";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND Name LIKE @q";
            using var cmd = new SQLiteCommand($"SELECT Id,Name FROM Suppliers WHERE {where} ORDER BY Name COLLATE NOCASE;", con);
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new SupplierRow { Id = Convert.ToInt32(r["Id"]), Name = Convert.ToString(r["Name"]) ?? "" });
            return list;
        }

        public static int AddSupplier(string name)
        {
            var n = (name ?? "").Trim();
            if (n.Length == 0) throw new Exception("Tedarikçi adı boş olamaz.");
            using var con = Open();
            using var cmd = new SQLiteCommand("INSERT INTO Suppliers(Name) VALUES(@n); SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@n", n);
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }

        public static int GetOrCreateSupplierId(string name)
        {
            var n = (name ?? "").Trim();
            if (n.Length == 0) throw new Exception("Tedarikçi adı boş olamaz.");
            using var con = Open();
            using (var f = new SQLiteCommand("SELECT Id FROM Suppliers WHERE LOWER(Name)=LOWER(@n) LIMIT 1;", con))
            {
                f.Parameters.AddWithValue("@n", n);
                var o = f.ExecuteScalar();
                if (o != null && o != DBNull.Value) return Convert.ToInt32(o);
            }
            using (var ins = new SQLiteCommand("INSERT INTO Suppliers(Name) VALUES(@n); SELECT last_insert_rowid();", con))
            {
                ins.Parameters.AddWithValue("@n", n);
                var idObj = ins.ExecuteScalar();
                return Convert.ToInt32(Convert.ToInt64(idObj));
            }
        }

        // ---------------- Expenses & Cash ----------------
        public sealed class ExpenseRow
        {
            public int Id { get; set; }
            public string ExpenseDate { get; set; } = "";
            public string Method { get; set; } = "cash";
            public double Amount { get; set; }
            public string? Category { get; set; }              // Ofis ödemeleri | Genel | Diğer
            public string? Description { get; set; }
            public int? SupplierId { get; set; }
            public string? SupplierName { get; set; }
        }

        public sealed class LedgerRow
        {
            public int Id { get; set; }
            public string TxType { get; set; } = "IN";         // IN|OUT
            public string Source { get; set; } = "PAYMENT";    // PAYMENT|EXPENSE|ADJUST
            public int? RefId { get; set; }
            public string Method { get; set; } = "cash";
            public double Amount { get; set; }
            public string TxDate { get; set; } = "";
            public string? Note { get; set; }
        }

        public sealed class MethodSummary
        {
            public string Method { get; set; } = "cash";
            public double InAmount { get; set; }
            public double OutAmount { get; set; }
            public double Net => InAmount - OutAmount;
        }

        public static int AddExpense(ExpenseRow e)
        {
            var m = (e.Method ?? "cash").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(m)) m = "cash";
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
INSERT INTO Expenses(ExpenseDate,Method,Amount,Category,Description,SupplierId)
VALUES(@d,@m,@a,@c,@desc,@sid);
SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@d", (e.ExpenseDate?.Trim().Length > 0 ? e.ExpenseDate : DateTime.Today.ToString("yyyy-MM-dd")));
            cmd.Parameters.AddWithValue("@m", m);
            cmd.Parameters.AddWithValue("@a", e.Amount);
            cmd.Parameters.AddWithValue("@c", (object?)e.Category ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@desc", (object?)e.Description ?? DBNull.Value);
            if (e.SupplierId.HasValue) cmd.Parameters.AddWithValue("@sid", e.SupplierId.Value); else cmd.Parameters.AddWithValue("@sid", DBNull.Value);
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }

        public static void UpdateExpense(ExpenseRow e)
        {
            var m = (e.Method ?? "cash").Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(m)) m = "cash";
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
UPDATE Expenses
   SET ExpenseDate=@d, Method=@m, Amount=@a, Category=@c, Description=@desc, SupplierId=@sid
 WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", e.Id);
            cmd.Parameters.AddWithValue("@d", (e.ExpenseDate?.Trim().Length > 0 ? e.ExpenseDate : DateTime.Today.ToString("yyyy-MM-dd")));
            cmd.Parameters.AddWithValue("@m", m);
            cmd.Parameters.AddWithValue("@a", e.Amount);
            cmd.Parameters.AddWithValue("@c", (object?)e.Category ?? DBNull.Value);
            cmd.Parameters.AddWithValue("@desc", (object?)e.Description ?? DBNull.Value);
            if (e.SupplierId.HasValue) cmd.Parameters.AddWithValue("@sid", e.SupplierId.Value); else cmd.Parameters.AddWithValue("@sid", DBNull.Value);
            cmd.ExecuteNonQuery();
        }

        public static void DeleteExpense(int id)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("DELETE FROM Expenses WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.ExecuteNonQuery();
        }

        public static List<ExpenseRow> GetExpenses(string fromDate, string toDate, string? method = null, string? search = null)
        {
            using var con = Open();
            var where = "e.ExpenseDate>=@f AND e.ExpenseDate<=@t";
            if (!string.IsNullOrWhiteSpace(method) && method!.ToLower() != "all") where += " AND e.Method=@m";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND (IFNULL(e.Category,'') LIKE @q OR IFNULL(e.Description,'') LIKE @q OR IFNULL(s.Name,'') LIKE @q)";

            var list = new List<ExpenseRow>();
            using var cmd = new SQLiteCommand($@"
SELECT e.Id, e.ExpenseDate, e.Method, e.Amount, e.Category, e.Description, e.SupplierId,
       s.Name AS SupplierName
FROM Expenses e
LEFT JOIN Suppliers s ON s.Id=e.SupplierId
WHERE {where}
ORDER BY e.ExpenseDate DESC, e.Id DESC;", con);
            cmd.Parameters.AddWithValue("@f", fromDate);
            cmd.Parameters.AddWithValue("@t", toDate);
            if (!string.IsNullOrWhiteSpace(method) && method!.ToLower() != "all") cmd.Parameters.AddWithValue("@m", method!.ToLower());
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new ExpenseRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    ExpenseDate = Convert.ToString(r["ExpenseDate"]) ?? "",
                    Method = Convert.ToString(r["Method"]) ?? "cash",
                    Amount = Convert.ToDouble(r["Amount"]),
                    Category = r["Category"] is DBNull ? null : Convert.ToString(r["Category"]),
                    Description = r["Description"] is DBNull ? null : Convert.ToString(r["Description"]),
                    SupplierId = r["SupplierId"] is DBNull ? (int?)null : Convert.ToInt32(r["SupplierId"]),
                    SupplierName = r["SupplierName"] is DBNull ? null : Convert.ToString(r["SupplierName"])
                });
            }
            return list;
        }

        public static List<LedgerRow> GetCashLedger(string fromDate, string toDate, string? method = null, string? search = null)
        {
            using var con = Open();
            var where = "TxDate>=@f AND TxDate<=@t";
            if (!string.IsNullOrWhiteSpace(method) && method!.ToLower() != "all") where += " AND Method=@m";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND IFNULL(Note,'') LIKE @q";
            var list = new List<LedgerRow>();
            using var cmd = new SQLiteCommand($@"
SELECT Id,TxType,Source,RefId,Method,Amount,TxDate,Note
FROM vCashLedger_All
WHERE {where}
ORDER BY TxDate DESC, Id DESC;", con);
            cmd.Parameters.AddWithValue("@f", fromDate);
            cmd.Parameters.AddWithValue("@t", toDate);
            if (!string.IsNullOrWhiteSpace(method) && method!.ToLower() != "all") cmd.Parameters.AddWithValue("@m", method!.ToLower());
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new LedgerRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    TxType = Convert.ToString(r["TxType"]) ?? "IN",
                    Source = Convert.ToString(r["Source"]) ?? "PAYMENT",
                    RefId = r["RefId"] is DBNull ? (int?)null : Convert.ToInt32(r["RefId"]),
                    Method = Convert.ToString(r["Method"]) ?? "cash",
                    Amount = Convert.ToDouble(r["Amount"]),
                    TxDate = Convert.ToString(r["TxDate"]) ?? "",
                    Note = r["Note"] is DBNull ? null : Convert.ToString(r["Note"])
                });
            }
            return list;
        }

        public static List<MethodSummary> GetCashSummary(string fromDate, string toDate)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand(@"
WITH agg AS (
    SELECT Method,
           SUM(CASE WHEN TxType='IN' THEN Amount ELSE 0 END) AS InAmount,
           SUM(CASE WHEN TxType='OUT' THEN Amount ELSE 0 END) AS OutAmount
    FROM vCashLedger_All
    WHERE TxDate>=@f AND TxDate<=@t
    GROUP BY Method
)
SELECT LOWER(TRIM(pm.Name)) AS Method,
       IFNULL(a.InAmount,0) AS InAmount,
       IFNULL(a.OutAmount,0) AS OutAmount
FROM PaymentMethods pm
LEFT JOIN agg a ON LOWER(TRIM(a.Method)) = LOWER(TRIM(pm.Name))
WHERE pm.IsActive = 1
ORDER BY pm.Name;", con);
            cmd.Parameters.AddWithValue("@f", fromDate);
            cmd.Parameters.AddWithValue("@t", toDate);
            var list = new List<MethodSummary>();
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                list.Add(new MethodSummary
                {
                    Method = Convert.ToString(r["Method"]) ?? "cash",
                    InAmount = Convert.ToDouble(r["InAmount"]),
                    OutAmount = Convert.ToDouble(r["OutAmount"])
                });
            }
            return list;
        }

        // -------------------- Migrasyon & İndeksler --------------------
        private static void ApplyIndicesAndMigrations(SQLiteConnection con)
        {
            using (var pragma = con.CreateCommand())
            {
                pragma.CommandText = @"
PRAGMA foreign_keys = ON;
PRAGMA journal_mode = WAL;
PRAGMA synchronous = NORMAL;";
                pragma.ExecuteNonQuery();
            }

            using var tx = con.BeginTransaction();
            try
            {
                int ver = 0;
                using (var get = new SQLiteCommand("PRAGMA user_version;", con, tx))
                {
                    var o = get.ExecuteScalar();
                    ver = Convert.ToInt32(o ?? 0);
                }

                if (ver < 1)
                {
                    SafeExec(con, tx, "ALTER TABLE Sales ADD COLUMN ProductId INTEGER NULL");

                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_sales_customer_receipt ON Sales(CustomerId, ReceiptNo)");
                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_sales_date ON Sales(OrderDate)");
                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_payments_sale ON Payments(SaleId)");
                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_deliveries_sale ON Deliveries(SaleId)");
                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_stockins_prod_date ON StockIns(ProductId, StockDate)");
                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_expenses_date ON Expenses(ExpenseDate)");

                    SafeExec(con, tx, @"
CREATE UNIQUE INDEX IF NOT EXISTS ux_sales_cust_receipt 
ON Sales(CustomerId, ReceiptNo)");

                    using var set = new SQLiteCommand("PRAGMA user_version=1;", con, tx);
                    set.ExecuteNonQuery();
                }

                // Migration to SaleItems (version 2)
                if (ver < 2)
                {
                    // Check if SaleItems table exists and has data
                    using (var check = new SQLiteCommand(@"
SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='SaleItems';", con, tx))
                    {
                        var tableExists = Convert.ToInt32(check.ExecuteScalar()) > 0;
                        if (tableExists)
                        {
                            using (var count = new SQLiteCommand("SELECT COUNT(*) FROM SaleItems;", con, tx))
                            {
                                var itemCount = Convert.ToInt32(count.ExecuteScalar());
                                // If SaleItems is empty, migrate existing Sales records
                                if (itemCount == 0)
                                {
                                    SafeExec(con, tx, @"
INSERT INTO SaleItems(SaleId, ProductName, Unit, UnitPerSqm, Quantity, Price, TotalAmount)
SELECT Id, ProductName, Unit, UnitPerSqm, Quantity, Price, 
       COALESCE(TotalAmount, IFNULL(Price,0)*IFNULL(Quantity,0))
FROM Sales;");
                                }
                            }
                        }
                    }

                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_saleitems_sale ON SaleItems(SaleId)");

                    using var set2 = new SQLiteCommand("PRAGMA user_version=2;", con, tx);
                    set2.ExecuteNonQuery();
                }

                // Migration to product-based deliveries (version 3)
                if (ver < 3)
                {
                    SafeExec(con, tx, "ALTER TABLE Deliveries ADD COLUMN SaleItemId INTEGER NULL");
                    SafeExec(con, tx, "CREATE INDEX IF NOT EXISTS idx_deliveries_saleitem ON Deliveries(SaleItemId)");

                    using var set3 = new SQLiteCommand("PRAGMA user_version=3;", con, tx);
                    set3.ExecuteNonQuery();
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }

        private static void SafeExec(SQLiteConnection con, SQLiteTransaction tx, string sql)
        {
            try
            {
                using var c = new SQLiteCommand(sql, con, tx);
                c.ExecuteNonQuery();
            }
            catch
            {
                // zaten var / çakışma vb. — sessiz geç
            }
        }
        // ------------------ /Migrasyon & İndeksler ---------------------

        // ===== Admin Panel modelleri/metotları =====
        public class PaymentMethodRow
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public bool IsActive { get; set; }
        }

        public static List<PaymentMethodRow> GetPaymentMethods(string? search, bool onlyActive)
        {
            var list = new List<PaymentMethodRow>();
            using var con = Open();
            var where = "1=1";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND Name LIKE @q";
            if (onlyActive) where += " AND IsActive=1";
            using var cmd = new SQLiteCommand($"SELECT Id,Name,IsActive FROM PaymentMethods WHERE {where} ORDER BY Name COLLATE NOCASE;", con);
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new PaymentMethodRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    Name = Convert.ToString(r["Name"]) ?? "",
                    IsActive = Convert.ToInt32(r["IsActive"]) == 1
                });
            return list;
        }

        public static int AddPaymentMethod(string name)
        {
            var n = (name ?? "").Trim().ToLowerInvariant();
            if (n.Length == 0) throw new Exception("Ödeme yöntemi adı boş olamaz.");
            using var con = Open();
            using var cmd = new SQLiteCommand("INSERT INTO PaymentMethods(Name,IsActive) VALUES(@n,1); SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@n", n);
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }

        public static void SetPaymentMethodActive(int id, bool isActive)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("UPDATE PaymentMethods SET IsActive=@a WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@a", isActive ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        public static void UpdatePaymentMethod(int id, string name)
        {
            var n = (name ?? "").Trim().ToLowerInvariant();
            if (n.Length == 0) throw new Exception("Ödeme yöntemi adı boş olamaz.");
            using var con = Open();
            using var tx = con.BeginTransaction();
            using (var chk = new SQLiteCommand("SELECT Id FROM PaymentMethods WHERE LOWER(Name)=LOWER(@n) AND Id<>@id;", con, tx))
            {
                chk.Parameters.AddWithValue("@n", n);
                chk.Parameters.AddWithValue("@id", id);
                var exists = chk.ExecuteScalar();
                if (exists != null) throw new Exception("Bu isimde bir ödeme yöntemi zaten var.");
            }
            using (var cmd = new SQLiteCommand("UPDATE PaymentMethods SET Name=@n WHERE Id=@id;", con, tx))
            {
                cmd.Parameters.AddWithValue("@n", n);
                cmd.Parameters.AddWithValue("@id", id);
                if (cmd.ExecuteNonQuery() == 0) throw new Exception("Ödeme yöntemi bulunamadı.");
            }
            tx.Commit();
        }

        public static bool DeletePaymentMethod(int id, out string reason)
        {
            reason = "";
            using var con = Open();
            
            // Ödeme yöntemi bilgisi
            string? name = null;
            using (var get = new SQLiteCommand("SELECT Name FROM PaymentMethods WHERE Id=@id;", con))
            {
                get.Parameters.AddWithValue("@id", id);
                var o = get.ExecuteScalar();
                if (o == null || o == DBNull.Value)
                {
                    reason = "Ödeme yöntemi bulunamadı.";
                    return false;
                }
                name = Convert.ToString(o);
            }
            var nameLower = (name ?? "").Trim().ToLowerInvariant();

            // Payments tablosunda bu ödeme yöntemi kullanılıyor mu kontrol et
            using (var chk = new SQLiteCommand("SELECT COUNT(*) FROM Payments WHERE LOWER(COALESCE(PaymentMethod,'cash'))=@n;", con))
            {
                chk.Parameters.AddWithValue("@n", nameLower);
                var count = Convert.ToInt32(chk.ExecuteScalar());
                if (count > 0)
                {
                    reason = $"Bu ödeme yöntemi {count} ödeme kaydında kullanılıyor. Silinemez.";
                    return false;
                }
            }

            // Sil
            using (var cmd = new SQLiteCommand("DELETE FROM PaymentMethods WHERE Id=@id;", con))
            {
                cmd.Parameters.AddWithValue("@id", id);
                if (cmd.ExecuteNonQuery() == 0)
                {
                    reason = "Ödeme yöntemi bulunamadı.";
                    return false;
                }
            }

            return true;
        }

        public class ExpenseCategoryRow
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public bool IsActive { get; set; }
        }

        public static List<ExpenseCategoryRow> GetExpenseCategories(string? search, bool onlyActive)
        {
            var list = new List<ExpenseCategoryRow>();
            using var con = Open();
            var where = "1=1";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND Name LIKE @q";
            if (onlyActive) where += " AND IsActive=1";
            using var cmd = new SQLiteCommand($"SELECT Id,Name,IsActive FROM ExpenseCategories WHERE {where} ORDER BY Name COLLATE NOCASE;", con);
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search!.Trim() + "%");
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new ExpenseCategoryRow
                {
                    Id = Convert.ToInt32(r["Id"]),
                    Name = Convert.ToString(r["Name"]) ?? "",
                    IsActive = Convert.ToInt32(r["IsActive"]) == 1
                });
            return list;
        }

        public static int AddExpenseCategory(string name)
        {
            var n = (name ?? "").Trim();
            if (n.Length == 0) throw new Exception("Kategori adı boş olamaz.");
            using var con = Open();
            using var cmd = new SQLiteCommand("INSERT INTO ExpenseCategories(Name,IsActive) VALUES(@n,1); SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@n", n);
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }

        public static void SetExpenseCategoryActive(int id, bool isActive)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("UPDATE ExpenseCategories SET IsActive=@a WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@a", isActive ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        public static void UpdateExpenseCategory(int id, string name)
        {
            var n = (name ?? "").Trim();
            if (n.Length == 0) throw new Exception("Kategori adı boş olamaz.");
            using var con = Open();
            using var tx = con.BeginTransaction();
            using (var chk = new SQLiteCommand("SELECT Id FROM ExpenseCategories WHERE LOWER(Name)=LOWER(@n) AND Id<>@id;", con, tx))
            {
                chk.Parameters.AddWithValue("@n", n);
                chk.Parameters.AddWithValue("@id", id);
                var exists = chk.ExecuteScalar();
                if (exists != null) throw new Exception("Bu isimde bir kategori zaten var.");
            }
            using (var cmd = new SQLiteCommand("UPDATE ExpenseCategories SET Name=@n WHERE Id=@id;", con, tx))
            {
                cmd.Parameters.AddWithValue("@n", n);
                cmd.Parameters.AddWithValue("@id", id);
                if (cmd.ExecuteNonQuery() == 0) throw new Exception("Kategori bulunamadı.");
            }
            tx.Commit();
        }

        public static bool DeleteExpenseCategory(int id, out string reason)
        {
            reason = "";
            using var con = Open();
            
            // Kategori bilgisi
            string? name = null;
            using (var get = new SQLiteCommand("SELECT Name FROM ExpenseCategories WHERE Id=@id;", con))
            {
                get.Parameters.AddWithValue("@id", id);
                var o = get.ExecuteScalar();
                if (o == null || o == DBNull.Value)
                {
                    reason = "Kategori bulunamadı.";
                    return false;
                }
                name = Convert.ToString(o);
            }

            // Expenses tablosunda bu kategori kullanılıyor mu kontrol et
            using (var chk = new SQLiteCommand("SELECT COUNT(*) FROM Expenses WHERE Category=@n;", con))
            {
                chk.Parameters.AddWithValue("@n", name);
                var count = Convert.ToInt32(chk.ExecuteScalar());
                if (count > 0)
                {
                    reason = $"Bu kategori {count} masraf kaydında kullanılıyor. Silinemez.";
                    return false;
                }
            }

            // Sil
            using (var cmd = new SQLiteCommand("DELETE FROM ExpenseCategories WHERE Id=@id;", con))
            {
                cmd.Parameters.AddWithValue("@id", id);
                if (cmd.ExecuteNonQuery() == 0)
                {
                    reason = "Kategori bulunamadı.";
                    return false;
                }
            }

            return true;
        }
        // Backward-compat shim for older code (Users.cs etc.)
        public static SQLiteConnection OpenDb() => Open();

    

        // ===== Suppliers Safe-CRUD Extensions (added) =====
        private static bool TableExists(string name)
        {
            using var con = Open();
            using var cmd = new SQLiteCommand("SELECT 1 FROM sqlite_master WHERE type='table' AND name=@n;", con);
            cmd.Parameters.AddWithValue("@n", name);
            return cmd.ExecuteScalar() != null;
        }

        public static int CountSupplierUsage(int supplierId)
        {
            using var con = Open();
            int total = 0;
            if (TableExists("Expenses"))
            {
                using var c2 = new SQLiteCommand("SELECT COUNT(*) FROM Expenses WHERE SupplierId=@id;", con);
                c2.Parameters.AddWithValue("@id", supplierId);
                total += Convert.ToInt32(c2.ExecuteScalar());
            }
            if (TableExists("PurchaseOrders"))
            {
                using var c2 = new SQLiteCommand("SELECT COUNT(*) FROM PurchaseOrders WHERE SupplierId=@id;", con);
                c2.Parameters.AddWithValue("@id", supplierId);
                total += Convert.ToInt32(c2.ExecuteScalar());
            }
            if (TableExists("SupplierLoads"))
            {
                using var c2 = new SQLiteCommand("SELECT COUNT(*) FROM SupplierLoads WHERE SupplierId=@id;", con);
                c2.Parameters.AddWithValue("@id", supplierId);
                total += Convert.ToInt32(c2.ExecuteScalar());
            }
            return total;
        }

        public static void UpdateSupplier(int id, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("İsim boş olamaz.");
            name = name.Trim();
            using var con = Open();
            using var tx = con.BeginTransaction();
            using (var chk = new SQLiteCommand("SELECT Id FROM Suppliers WHERE LOWER(Name)=LOWER(@n) AND Id<>@id;", con, tx))
            {
                chk.Parameters.AddWithValue("@n", name);
                chk.Parameters.AddWithValue("@id", id);
                var exists = chk.ExecuteScalar();
                if (exists != null) throw new Exception("Bu isimde bir tedarikçi zaten var.");
            }
            using (var cmd = new SQLiteCommand("UPDATE Suppliers SET Name=@n WHERE Id=@id;", con, tx))
            {
                cmd.Parameters.AddWithValue("@n", name);
                cmd.Parameters.AddWithValue("@id", id);
                if (cmd.ExecuteNonQuery()==0) throw new Exception("Tedarikçi bulunamadı.");
            }
            tx.Commit();
        }

        public static bool DeleteSupplier(int id)
        {
            using var con = Open();
            if (CountSupplierUsage(id) > 0) return false;
            using var cmd = new SQLiteCommand("DELETE FROM Suppliers WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            return cmd.ExecuteNonQuery() > 0;
        }
        // ===== end Suppliers Safe-CRUD Extensions =====

        // ===== MaterialTypes (Settings) =====
        public class MaterialTypeRow
        {
            public int Id { get; set; }
            public string Name { get; set; } = "";
            public bool IsActive { get; set; } = true;
        }

        private static void EnsureMaterialTypes(SQLiteConnection con)
        {
            using (var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS MaterialTypes(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL UNIQUE
);", con))
            {
                cmd.ExecuteNonQuery();
            }
            // Add IsActive if missing
            using (var info = new SQLiteCommand("PRAGMA table_info(MaterialTypes);", con))
            using (var r = info.ExecuteReader())
            {
                bool hasIsActive = false;
                while (r.Read())
                {
                    if (string.Equals(r["name"]?.ToString(), "IsActive", StringComparison.OrdinalIgnoreCase))
                    {
                        hasIsActive = true;
                        break;
                    }
                }
                if (!hasIsActive)
                {
                    using var alter = new SQLiteCommand("ALTER TABLE MaterialTypes ADD COLUMN IsActive INTEGER NOT NULL DEFAULT 1;", con);
                    alter.ExecuteNonQuery();
                }
            }
        }

        public static System.Collections.Generic.List<MaterialTypeRow> GetMaterialTypes(string? search, bool onlyActive)
        {
            using var con = Open();
            EnsureMaterialTypes(con);
            var list = new System.Collections.Generic.List<MaterialTypeRow>();
            string where = "1=1";
            if (!string.IsNullOrWhiteSpace(search)) where += " AND Name LIKE @q";
            if (onlyActive) where += " AND IsActive=1";
            using var cmd = new SQLiteCommand($"SELECT Id,Name,IsActive FROM MaterialTypes WHERE {where} ORDER BY Name COLLATE NOCASE;", con);
            if (!string.IsNullOrWhiteSpace(search)) cmd.Parameters.AddWithValue("@q", "%" + search.Trim() + "%");
            using var r = cmd.ExecuteReader();
            while (r.Read())
                list.Add(new MaterialTypeRow { Id = r.GetInt32(0), Name = r.GetString(1), IsActive = r.GetInt32(2) == 1 });
            return list;
        }

        public static int AddMaterialType(string name)
        {
            var n = (name ?? "").Trim();
            if (n.Length == 0) throw new Exception("Materyal türü adı boş olamaz.");
            using var con = Open();
            EnsureMaterialTypes(con);
            using var cmd = new SQLiteCommand("INSERT INTO MaterialTypes(Name,IsActive) VALUES(@n,1); SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@n", n);
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }

        public static void UpdateMaterialType(int id, string name)
        {
            var n = (name ?? "").Trim();
            if (n.Length == 0) throw new Exception("Materyal türü adı boş olamaz.");
            using var con = Open();
            EnsureMaterialTypes(con);
            using var cmd = new SQLiteCommand("UPDATE MaterialTypes SET Name=@n WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@n", n);
            cmd.Parameters.AddWithValue("@id", id);
            if (cmd.ExecuteNonQuery()==0) throw new Exception("Kayıt bulunamadı.");
        }

        public static void SetMaterialTypeActive(int id, bool isActive)
        {
            using var con = Open();
            EnsureMaterialTypes(con);
            using var cmd = new SQLiteCommand("UPDATE MaterialTypes SET IsActive=@a WHERE Id=@id;", con);
            cmd.Parameters.AddWithValue("@id", id);
            cmd.Parameters.AddWithValue("@a", isActive ? 1 : 0);
            cmd.ExecuteNonQuery();
        }

        public static bool DeleteMaterialType(int id, out string reason)
        {
            reason = "";
            using var con = Open();
            EnsureMaterialTypes(con);
            EnsureSupplierLoads(con);
            
            // Materyal türü bilgisi
            string? name = null;
            using (var get = new SQLiteCommand("SELECT Name FROM MaterialTypes WHERE Id=@id;", con))
            {
                get.Parameters.AddWithValue("@id", id);
                var o = get.ExecuteScalar();
                if (o == null || o == DBNull.Value)
                {
                    reason = "Materyal türü bulunamadı.";
                    return false;
                }
                name = Convert.ToString(o);
            }

            // SupplierLoads tablosunda bu materyal türü kullanılıyor mu kontrol et
            using (var chk = new SQLiteCommand("SELECT COUNT(*) FROM SupplierLoads WHERE MaterialTypeId=@id;", con))
            {
                chk.Parameters.AddWithValue("@id", id);
                var count = Convert.ToInt32(chk.ExecuteScalar());
                if (count > 0)
                {
                    reason = $"Bu materyal türü {count} tedarikçi yükleme kaydında kullanılıyor. Silinemez.";
                    return false;
                }
            }

            // Sil
            using (var cmd = new SQLiteCommand("DELETE FROM MaterialTypes WHERE Id=@id;", con))
            {
                cmd.Parameters.AddWithValue("@id", id);
                if (cmd.ExecuteNonQuery() == 0)
                {
                    reason = "Materyal türü bulunamadı.";
                    return false;
                }
            }

            return true;
        }
        // ===== end MaterialTypes =====

        // ===== SupplierLoads =====
        private static void EnsureSupplierLoads(SQLiteConnection con)
        {
            using var cmd = new SQLiteCommand(@"
CREATE TABLE IF NOT EXISTS SupplierLoads(
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    At TEXT NOT NULL,
    SupplierId INTEGER NOT NULL,
    MaterialTypeId INTEGER NOT NULL,
    Tons REAL NOT NULL,
    Note TEXT NULL,
    FOREIGN KEY(SupplierId) REFERENCES Suppliers(Id),
    FOREIGN KEY(MaterialTypeId) REFERENCES MaterialTypes(Id)
);", con);
            cmd.ExecuteNonQuery();
        }

        public static int AddSupplierLoad(DateTime at, int supplierId, int materialTypeId, double tons, string note)
        {
            using var con = Open();
            EnsureMaterialTypes(con);
            EnsureSupplierLoads(con);
            using var cmd = new SQLiteCommand("INSERT INTO SupplierLoads(At,SupplierId,MaterialTypeId,Tons,Note) VALUES(@at,@sid,@mid,@t,@n); SELECT last_insert_rowid();", con);
            cmd.Parameters.AddWithValue("@at", at.ToString("yyyy-MM-dd HH:mm:ss"));
            cmd.Parameters.AddWithValue("@sid", supplierId);
            cmd.Parameters.AddWithValue("@mid", materialTypeId);
            cmd.Parameters.AddWithValue("@t", tons);
            cmd.Parameters.AddWithValue("@n", note ?? "");
            var idObj = cmd.ExecuteScalar();
            return Convert.ToInt32(Convert.ToInt64(idObj));
        }
        // ===== end SupplierLoads =====

public static System.Collections.Generic.List<MyuSales.Views.SupplierLoadRow> GetSupplierLoads(DateTime from, DateTime to)
{
    var list = new System.Collections.Generic.List<MyuSales.Views.SupplierLoadRow>();
    using var con = Open();
    EnsureMaterialTypes(con);
    EnsureSupplierLoads(con);
    string sql = @"SELECT sl.Id, sl.At, s.Name as SupplierName, m.Name as MaterialName, sl.Tons, sl.Note
                   FROM SupplierLoads sl
                   JOIN Suppliers s ON s.Id = sl.SupplierId
                   JOIN MaterialTypes m ON m.Id = sl.MaterialTypeId
                   WHERE datetime(sl.At) BETWEEN datetime(@f) AND datetime(@t)
                   ORDER BY sl.At DESC";
    using var cmd = new SQLiteCommand(sql, con);
    cmd.Parameters.AddWithValue("@f", from.ToString("yyyy-MM-dd HH:mm:ss"));
    cmd.Parameters.AddWithValue("@t", to.ToString("yyyy-MM-dd HH:mm:ss"));
    using var r = cmd.ExecuteReader();
    while (r.Read())
    {
        var row = new MyuSales.Views.SupplierLoadRow
        {
            Id = r.GetInt32(0),
            At = DateTime.Parse(r.GetString(1)),
            SupplierName = r.GetString(2),
            MaterialName = r.GetString(3),
            Tons = r.GetDouble(4),
            Note = r.IsDBNull(5) ? "" : r.GetString(5)
        };
        list.Add(row);
    }
    return list;
}

        /// <summary>
        /// Çift onay ve kimlik doğrulamasından sonra kesin silme:
        /// Payments -> Deliveries -> Sales sırasıyla.
        /// Müşteri silinmez, sadece sipariş ve ilgili veriler silinir.
        /// </summary>
        public static bool DeleteSaleHard(int saleId, out string reason)
        {
            reason = string.Empty;
            using var con = OpenDb();
            using var tx = con.BeginTransaction();
            try
            {
                using (var cmd = new SQLiteCommand("DELETE FROM Payments WHERE SaleId=@id;", con, tx))
                { cmd.Parameters.AddWithValue("@id", saleId); cmd.ExecuteNonQuery(); }
                using (var cmd = new SQLiteCommand("DELETE FROM Deliveries WHERE SaleId=@id;", con, tx))
                { cmd.Parameters.AddWithValue("@id", saleId); cmd.ExecuteNonQuery(); }

                long customerId = -1;
                using (var cmd = new SQLiteCommand("SELECT CustomerId FROM Sales WHERE Id=@id;", con, tx))
                {
                    cmd.Parameters.AddWithValue("@id", saleId);
                    var o = cmd.ExecuteScalar();
                    if (o != null && o != DBNull.Value) customerId = Convert.ToInt64(o);
                }

                using (var del = new SQLiteCommand("DELETE FROM Sales WHERE Id=@id;", con, tx))
                {
                    del.Parameters.AddWithValue("@id", saleId);
                    if (del.ExecuteNonQuery() != 1) { tx.Rollback(); reason = "Satış bulunamadı."; return false; }
                }

                // Müşteri silinmemeli, sadece sipariş silinmeli
                // if (customerId > 0)
                // {
                //     using var cmd = new SQLiteCommand("DELETE FROM Customers WHERE Id=@cid;", con, tx);
                //     cmd.Parameters.AddWithValue("@cid", customerId);
                //     cmd.ExecuteNonQuery();
                // }

                tx.Commit();
                return true;
            }
            catch (Exception ex)
            {
                try { tx.Rollback(); } catch {}
                reason = "Silme sırasında hata: " + ex.Message;
                return false;
            }
        }
}
}
