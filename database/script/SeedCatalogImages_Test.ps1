# Chỉ gắn năm ảnh mẫu đã duyệt vào SingleStoreSupermarket_Test.
# Chạy sau 05_MigrateProductsForM06_Test.sql và 06_SeedCatalogSamples_Test.sql.
param(
    [string]$ConnectionString = $env:SUPERMARKET_TEST_DB_CONNECTION_STRING
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$expectedDatabase = 'SingleStoreSupermarket_Test'
$maxImageBytes = 5MB

if ([string]::IsNullOrWhiteSpace($ConnectionString)) {
    throw 'Thiếu SUPERMARKET_TEST_DB_CONNECTION_STRING.'
}

$builder = [System.Data.SqlClient.SqlConnectionStringBuilder]::new($ConnectionString)
if (-not [string]::Equals($builder.InitialCatalog, $expectedDatabase, [StringComparison]::Ordinal)) {
    throw "Connection string phải chỉ đến $expectedDatabase."
}

$assetDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\docs\02-System-Design\UI-Assets\images'))
$samples = @(
    @{ Category = 'Rau củ'; Name = 'Xà lách xoăn'; File = 'ảnh rau xà lách.jpg' },
    @{ Category = 'Trái cây'; Name = 'Cam sành'; File = 'ảnh cam.jpg' },
    @{ Category = 'Trái cây'; Name = 'Bơ sáp'; File = 'ảnh bơ.jpg' },
    @{ Category = 'Đồ khô & gia vị'; Name = 'Gạo ST25'; File = 'ảnh gạo.webp' },
    @{ Category = 'Đồ khô & gia vị'; Name = 'Nước mắm truyền thống'; File = 'ảnh nước mắm.jpg' }
)

function Get-ImageFormat([byte[]]$Bytes) {
    if ($Bytes.Length -ge 3 -and $Bytes[0] -eq 0xFF -and $Bytes[1] -eq 0xD8 -and $Bytes[2] -eq 0xFF) {
        return 'JPEG'
    }
    if ($Bytes.Length -ge 8 -and
        [BitConverter]::ToString($Bytes, 0, 8) -eq '89-50-4E-47-0D-0A-1A-0A') {
        return 'PNG'
    }
    if ($Bytes.Length -ge 12 -and
        [Text.Encoding]::ASCII.GetString($Bytes, 0, 4) -eq 'RIFF' -and
        [Text.Encoding]::ASCII.GetString($Bytes, 8, 4) -eq 'WEBP') {
        return 'WebP'
    }
    throw 'Ảnh mẫu có định dạng byte không hỗ trợ.'
}

# Đọc và xác thực toàn bộ file trước khi bắt đầu bất kỳ thay đổi SQL nào.
foreach ($sample in $samples) {
    $imagePath = Join-Path $assetDirectory $sample.File
    if (-not [IO.File]::Exists($imagePath)) {
        throw "Thiếu file ảnh mẫu: $($sample.File)."
    }
    $bytes = [IO.File]::ReadAllBytes($imagePath)
    if ($bytes.Length -eq 0 -or $bytes.Length -gt $maxImageBytes) {
        throw "Ảnh mẫu $($sample.File) phải lớn hơn 0 và không vượt 5 MB."
    }
    $sample['Bytes'] = $bytes
    $sample['Format'] = Get-ImageFormat $bytes
    if ([IO.Path]::GetExtension($sample.File) -eq '.webp' -and $sample.Format -ne 'WebP') {
        Write-Warning "$($sample.File) có đuôi .webp nhưng nội dung thật là $($sample.Format); lưu đúng byte gốc."
    }
}

$connection = [System.Data.SqlClient.SqlConnection]::new($ConnectionString)
try {
    $connection.Open()
    $guard = $connection.CreateCommand()
    try {
        $guard.CommandText = 'SELECT DB_NAME()'
        $actualDatabase = [string]$guard.ExecuteScalar()
        if (-not [string]::Equals($actualDatabase, $expectedDatabase, [StringComparison]::Ordinal)) {
            throw "Kết nối thực tế không đến $expectedDatabase."
        }
    }
    finally {
        $guard.Dispose()
    }

    $transaction = $connection.BeginTransaction()
    $results = New-Object 'System.Collections.Generic.List[string]'
    try {
        foreach ($sample in $samples) {
            $lookup = $connection.CreateCommand()
            try {
                $lookup.Transaction = $transaction
                $lookup.CommandText = @'
SELECT p.ProductId
FROM dbo.Products AS p
JOIN dbo.Categories AS c ON c.CategoryId = p.CategoryId
WHERE p.Name COLLATE Latin1_General_100_BIN2 = @Name
  AND c.Name COLLATE Latin1_General_100_BIN2 = @Category
'@
                [void]$lookup.Parameters.Add('@Name', [System.Data.SqlDbType]::NVarChar, 150)
                $lookup.Parameters['@Name'].Value = $sample.Name
                [void]$lookup.Parameters.Add('@Category', [System.Data.SqlDbType]::NVarChar, 100)
                $lookup.Parameters['@Category'].Value = $sample.Category
                $reader = $lookup.ExecuteReader()
                try {
                    $ids = New-Object 'System.Collections.Generic.List[int]'
                    while ($reader.Read()) { $ids.Add($reader.GetInt32(0)) }
                }
                finally {
                    $reader.Dispose()
                }
            }
            finally {
                $lookup.Dispose()
            }
            if ($ids.Count -ne 1) {
                throw "Cần đúng một sản phẩm mẫu $($sample.Name) trong $($sample.Category); tìm thấy $($ids.Count)."
            }

            # Không ghi đè ảnh người dùng đã lưu; chạy lại script sẽ bỏ qua ảnh đã gắn.
            $update = $connection.CreateCommand()
            try {
                $update.Transaction = $transaction
                $update.CommandText = 'UPDATE dbo.Products SET ImageData = @ImageData WHERE ProductId = @ProductId AND ImageData IS NULL'
                [void]$update.Parameters.Add('@ImageData', [System.Data.SqlDbType]::VarBinary, -1)
                $update.Parameters['@ImageData'].Value = $sample.Bytes
                [void]$update.Parameters.Add('@ProductId', [System.Data.SqlDbType]::Int)
                $update.Parameters['@ProductId'].Value = $ids[0]
                $affected = $update.ExecuteNonQuery()
                if ($affected -gt 1) { throw 'Cập nhật ảnh đã tác động nhiều hơn một sản phẩm.' }
                $results.Add("$($sample.Name): $affected ảnh mới, $($sample.Bytes.Length) bytes, $($sample.Format).")
            }
            finally {
                $update.Dispose()
            }
        }
        $transaction.Commit()
        foreach ($result in $results) { Write-Output $result }
    }
    catch {
        try { $transaction.Rollback() } catch { }
        throw
    }
    finally {
        $transaction.Dispose()
    }
}
finally {
    $connection.Dispose()
}
