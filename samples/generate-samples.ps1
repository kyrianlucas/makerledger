# Generates realistic, entirely made-up Etsy "Order Items" CSV exports for the two demo shops.
# Fixed random seed = the same files every time. Run from the repo root:
#   powershell -ExecutionPolicy Bypass -File samples/generate-samples.ps1
# Column names follow Etsy's Shop Manager > Settings > Options > Download Data > Orders > "Order Items" export.

$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$inv = [Globalization.CultureInfo]::InvariantCulture

$columns = @('Sale Date','Item Name','Buyer','Quantity','Price','Coupon Code','Coupon Details','Discount Amount','Shipping Discount',
  'Order Shipping','Order Sales Tax','Item Total','Currency','Transaction ID','Listing ID','Date Paid','Date Shipped','Ship Name',
  'Ship Address1','Ship Address2','Ship City','Ship State','Ship Zipcode','Ship Country','Order ID','Variations','Order Type',
  'Listings Type','Payment Type','InPerson Discount','InPerson Location','VAT Paid by Buyer','SKU')

function Format-CsvField([string]$value) {
  if ($null -eq $value) { return '' }
  if ($value -match '[",\r\n]') { return '"' + $value.Replace('"', '""') + '"' }
  return $value
}

function Format-Money([decimal]$amount) { return $amount.ToString('0.00', $inv) }

function New-OrderDates([Random]$rng, [int]$count) {
  # More orders closer to the holidays: pick a day with a weight that grows towards December.
  $start = [datetime]'2026-07-01'; $days = 168   # 1 Jul .. 15 Dec 2026
  $dates = for ($i = 0; $i -lt $count; $i++) {
    $d = [int][Math]::Floor($days * [Math]::Sqrt($rng.NextDouble()))
    $start.AddDays($d)
  }
  return $dates | Sort-Object
}

function Write-Shop($fileName, $seed, $orderCount, $currency, $catalog, $isDigital, $shipping, $taxRates, $places) {
  $rng = [Random]::new($seed)
  $orderId = [long]3412000000 + $seed * 1000
  $txnId = [long]4170000000 + $seed * 10000
  $lines = [Collections.Generic.List[string]]::new()
  $lines.Add(($columns | ForEach-Object { Format-CsvField $_ }) -join ',')

  foreach ($date in (New-OrderDates $rng $orderCount)) {
    $orderId += $rng.Next(3, 400)
    $itemCount = if ($rng.NextDouble() -lt 0.15) { 2 } else { 1 }
    $picked = 1..$itemCount | ForEach-Object {
      $roll = $rng.NextDouble(); $acc = 0.0
      foreach ($p in $catalog) { $acc += $p.Weight; if ($roll -le $acc) { $p; break } }
    } | Sort-Object Sku -Unique

    $items = foreach ($p in $picked) {
      $qty = if ($isDigital -and $rng.NextDouble() -lt 0.2) { 2 } else { 1 }
      [pscustomobject]@{ P = $p; Qty = $qty; Total = [decimal]$p.Price * $qty }
    }
    $itemsTotal = ($items | Measure-Object Total -Sum).Sum
    $coupon = $rng.NextDouble() -lt 0.12
    $discount = if ($coupon) { [Math]::Round([decimal]$itemsTotal * 0.10, 2, [MidpointRounding]::AwayFromZero) } else { [decimal]0 }
    $place = $places[$rng.Next($places.Count)]
    $taxRate = if ($place.ContainsKey('TaxRate')) { [decimal]$place.TaxRate } else { [decimal]$taxRates[$rng.Next($taxRates.Count)] }
    $tax = [Math]::Round(([decimal]$itemsTotal - $discount + $shipping) * $taxRate, 2, [MidpointRounding]::AwayFromZero)
    $buyer = 'buyer_' + $rng.Next(0x10000, 0xFFFFF).ToString('x')
    $saleDate = $date.ToString('MM/dd/yy', $inv)
    $shipped = if ($isDigital) { '' } else { $date.AddDays(2).ToString('MM/dd/yy', $inv) }
    $buyerNo = $rng.Next(100, 999)

    foreach ($it in $items) {
      $txnId += $rng.Next(1, 50)
      $row = @(
        $saleDate, $it.P.Name, $buyer, $it.Qty, (Format-Money $it.P.Price),
        $(if ($coupon) { 'HOLIDAY10' } else { '' }), $(if ($coupon) { '% off: 10' } else { '' }),
        (Format-Money $discount), '0.00', (Format-Money $shipping), (Format-Money $tax), (Format-Money $it.Total),
        $currency, $txnId, $it.P.ListingId, $saleDate, $shipped,
        $(if ($isDigital) { '' } else { "Sample Buyer $buyerNo" }),
        $(if ($isDigital) { '' } else { "$buyerNo Example Street" }), '',
        $(if ($isDigital) { '' } else { $place.City }), $(if ($isDigital) { '' } else { $place.State }),
        $(if ($isDigital) { '' } else { $place.Zip }), $place.Country,
        $orderId, $it.P.Variation, 'online', $(if ($isDigital) { 'digital' } else { 'physical' }), 'online_cc', '', '', '', $it.P.Sku
      )
      $lines.Add(($row | ForEach-Object { Format-CsvField ([string]$_) }) -join ',')
    }
  }

  $path = Join-Path $here $fileName
  [IO.File]::WriteAllLines($path, $lines, [Text.UTF8Encoding]::new($true))   # Etsy exports start with a BOM
  "{0}: {1} rows" -f $fileName, ($lines.Count - 1)
}

$canada = @(
  @{ City = 'Toronto'; State = 'ON'; Zip = 'M5V 0A0'; Country = 'Canada'; TaxRate = 0.13 },
  @{ City = 'Calgary'; State = 'AB'; Zip = 'T2P 0A0'; Country = 'Canada'; TaxRate = 0.05 },
  @{ City = 'Vancouver'; State = 'BC'; Zip = 'V6B 0A0'; Country = 'Canada'; TaxRate = 0.12 },
  @{ City = 'Halifax'; State = 'NS'; Zip = 'B3H 0A0'; Country = 'Canada'; TaxRate = 0.14 },
  @{ City = 'Seattle'; State = 'WA'; Zip = '98101'; Country = 'United States'; TaxRate = 0 }
)

Write-Shop 'demo-jade-and-hour_order-items_2026.csv' 7 48 'CAD' @(
  [pscustomobject]@{ Sku = 'JBW-CLASSIC'; Name = 'Jade Bracelet Watch, Classic - natural green jade, gold tone face'; Price = 89.00; ListingId = 1789012345; Variation = 'Band size:Medium'; Weight = 0.55 },
  [pscustomobject]@{ Sku = 'JBW-PETITE'; Name = 'Jade Stretch Watch, Petite - dainty jade beads'; Price = 79.00; ListingId = 1789012346; Variation = 'Band size:Small'; Weight = 0.37 },
  [pscustomobject]@{ Sku = 'JBW-ROSE'; Name = 'Rose Quartz & Jade Watch, "Blush" edition'; Price = 109.00; ListingId = 1789012399; Variation = 'Band size:Medium'; Weight = 0.08 }
) $false ([decimal]12.00) @(0.05, 0.13, 0.15, 0.05, 0) $canada

Write-Shop 'demo-pixel-meadow-prints_order-items_2026.csv' 11 96 'USD' @(
  [pscustomobject]@{ Sku = 'DP-MISTY'; Name = 'Misty Mountains Digital Print, printable wall art'; Price = 12.00; ListingId = 1690011001; Variation = 'Format:Instant download'; Weight = 0.42 },
  [pscustomobject]@{ Sku = 'DP-KOI-SET'; Name = 'Koi Pond Watercolour Printable Set (3 prints)'; Price = 18.00; ListingId = 1690011002; Variation = 'Format:Instant download'; Weight = 0.28 },
  [pscustomobject]@{ Sku = 'DP-BOTANIC'; Name = 'Botanical Line Art Bundle, 6 printables'; Price = 15.00; ListingId = 1690011003; Variation = 'Format:Instant download'; Weight = 0.25 },
  [pscustomobject]@{ Sku = 'DP-CUSTOM'; Name = 'Custom Pet Portrait, digital file'; Price = 35.00; ListingId = 1690011099; Variation = 'Style:Watercolour'; Weight = 0.05 }
) $true ([decimal]0) @(0, 0, 0.07, 0.0825) @(
  @{ Country = 'United States' }, @{ Country = 'Canada' }, @{ Country = 'United Kingdom' }, @{ Country = 'United States' }
)
