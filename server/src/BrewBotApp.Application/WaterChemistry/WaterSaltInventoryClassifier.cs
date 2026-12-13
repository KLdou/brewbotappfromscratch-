using System.Globalization;
using BrewBotApp.Application.WaterChemistry.Models.Queries;
using BrewBotApp.Application.WaterChemistry.Models.Results;
using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry;

internal static class WaterSaltInventoryClassifier
{
    public static (
        IReadOnlyList<WaterSaltInventoryAvailability> Availability,
        IReadOnlyList<WaterSaltInventoryIssue> Issues
    ) ClassifyAndComputeAvailability(
        IReadOnlyList<WaterSaltInventoryPackageRecord> packages,
        IReadOnlyList<WaterSaltInventoryReservationRecord> activeReservations,
        IReadOnlyList<WaterSaltInventoryBinding>? explicitBindings,
        bool includeExpiredStock,
        DateOnly todayUtc
    )
    {
        var byItem = new Dictionary<Guid, SaltType>();
        var byCanonical = new Dictionary<Guid, SaltType>();

        if (explicitBindings is not null)
        {
            foreach (var binding in explicitBindings)
            {
                if (binding.InventoryItemId.HasValue)
                {
                    byItem[binding.InventoryItemId.Value] = binding.SaltType;
                }
                else if (binding.CanonicalIngredientId.HasValue)
                {
                    byCanonical[binding.CanonicalIngredientId.Value] = binding.SaltType;
                }
            }
        }

        var issues = new List<WaterSaltInventoryIssue>();
        var usablePackages =
            new List<(SaltType SaltType, WaterSaltInventoryPackageRecord Package)>();

        foreach (var package in packages)
        {
            if (package.CurrentAmount <= 0m)
            {
                continue;
            }

            SaltType? resolvedSalt = null;
            var hasExplicitBinding = false;

            if (byItem.TryGetValue(package.InventoryItemId, out var boundByItem))
            {
                resolvedSalt = boundByItem;
                hasExplicitBinding = true;
            }
            else if (
                package.CanonicalIngredientId.HasValue
                && byCanonical.TryGetValue(
                    package.CanonicalIngredientId.Value,
                    out var boundByCanon
                )
            )
            {
                resolvedSalt = boundByCanon;
                hasExplicitBinding = true;
            }
            else if (
                TryClassifyByMetadata(
                    package,
                    out var detectedSalt,
                    out var issueCode,
                    out var issueMessage
                )
            )
            {
                resolvedSalt = detectedSalt;
            }
            else if (issueCode is not null)
            {
                issues.Add(
                    new WaterSaltInventoryIssue(
                        package.InventoryItemId,
                        package.OriginalName,
                        issueCode,
                        issueMessage!
                    )
                );
                continue;
            }

            if (!resolvedSalt.HasValue)
            {
                if (hasExplicitBinding)
                {
                    continue;
                }

                continue;
            }

            if (!string.Equals(package.InitialUnit, "g", StringComparison.Ordinal))
            {
                issues.Add(
                    new WaterSaltInventoryIssue(
                        package.InventoryItemId,
                        package.OriginalName,
                        "NonGramUnit",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Package '{package.OriginalName}' uses unit '{package.InitialUnit}' instead of 'g' and was excluded from gram salt dosage caps."
                        )
                    )
                );
                continue;
            }

            if (
                !includeExpiredStock
                && package.BestBefore.HasValue
                && package.BestBefore.Value < todayUtc
            )
            {
                issues.Add(
                    new WaterSaltInventoryIssue(
                        package.InventoryItemId,
                        package.OriginalName,
                        "ExpiredPackage",
                        string.Create(
                            CultureInfo.InvariantCulture,
                            $"Package '{package.OriginalName}' expired on {package.BestBefore.Value:yyyy-MM-dd} and was excluded because IncludeExpiredStock is false."
                        )
                    )
                );
                continue;
            }

            usablePackages.Add((resolvedSalt.Value, package));
        }

        var packageReservedByItem = new Dictionary<Guid, decimal>();
        var canonicalReservedByCanonical = new Dictionary<Guid, decimal>();

        foreach (var reservation in activeReservations)
        {
            if (reservation.ReservedAmount <= 0m)
            {
                continue;
            }

            if (reservation.InventoryItemId.HasValue)
            {
                var id = reservation.InventoryItemId.Value;
                packageReservedByItem[id] =
                    packageReservedByItem.GetValueOrDefault(id) + reservation.ReservedAmount;
            }
            else if (reservation.CanonicalIngredientId.HasValue)
            {
                var id = reservation.CanonicalIngredientId.Value;
                canonicalReservedByCanonical[id] =
                    canonicalReservedByCanonical.GetValueOrDefault(id) + reservation.ReservedAmount;
            }
        }

        var rawBuckets =
            new List<(
                SaltType SaltType,
                Guid? CanonicalIngredientId,
                decimal OnHand,
                decimal PkgReserved,
                decimal BucketPkgFree,
                List<Guid> PackageIds
            )>();
        foreach (var saltGroup in usablePackages.GroupBy(x => x.SaltType).OrderBy(g => (int)g.Key))
        {
            foreach (var bucket in saltGroup.GroupBy(x => x.Package.CanonicalIngredientId))
            {
                decimal onHand = 0m;
                decimal pkgReservedTotal = 0m;
                decimal bucketPkgFree = 0m;
                var packageIds = new List<Guid>();
                foreach (var entry in bucket.OrderBy(x => x.Package.InventoryItemId))
                {
                    var pkg = entry.Package;
                    packageIds.Add(pkg.InventoryItemId);
                    onHand += pkg.CurrentAmount;

                    var pkgReserved = packageReservedByItem.GetValueOrDefault(pkg.InventoryItemId);
                    pkgReservedTotal += pkgReserved;
                    bucketPkgFree += Math.Max(0m, pkg.CurrentAmount - pkgReserved);
                }

                rawBuckets.Add(
                    (saltGroup.Key, bucket.Key, onHand, pkgReservedTotal, bucketPkgFree, packageIds)
                );
            }
        }

        var canonicalAllocatedByBucketIndex = new decimal[rawBuckets.Count];
        foreach (
            var canonGroup in rawBuckets
                .Select((bucket, index) => (bucket, index))
                .Where(x => x.bucket.CanonicalIngredientId.HasValue)
                .GroupBy(x => x.bucket.CanonicalIngredientId!.Value)
        )
        {
            var indices = canonGroup.Select(x => x.index).ToList();
            var canonReserved = canonicalReservedByCanonical.GetValueOrDefault(canonGroup.Key);
            if (canonReserved <= 0m)
            {
                continue;
            }

            var totalCanonPkgFree = indices.Sum(i => rawBuckets[i].BucketPkgFree);
            var cappedCanonReserved = Math.Min(canonReserved, totalCanonPkgFree);
            var excess = canonReserved - cappedCanonReserved;
            var remainingToAllocate = cappedCanonReserved;
            var remainingFreePool = totalCanonPkgFree;

            for (var pos = 0; pos < indices.Count; pos++)
            {
                var idx = indices[pos];
                var bucketFree = rawBuckets[idx].BucketPkgFree;
                var restFreePool = remainingFreePool - bucketFree;
                decimal alloc;
                if (pos == indices.Count - 1)
                {
                    alloc = remainingToAllocate;
                }
                else
                {
                    var desired =
                        remainingFreePool > 0m
                            ? Math.Round(
                                remainingToAllocate * (bucketFree / remainingFreePool),
                                6,
                                MidpointRounding.AwayFromZero
                            )
                            : 0m;
                    var minAlloc = Math.Max(0m, remainingToAllocate - restFreePool);
                    var maxAlloc = Math.Min(remainingToAllocate, bucketFree);
                    alloc = Math.Clamp(desired, minAlloc, maxAlloc);
                }

                canonicalAllocatedByBucketIndex[idx] = alloc;
                remainingToAllocate -= alloc;
                remainingFreePool = restFreePool;
            }

            if (excess > 0m && indices.Count > 0)
            {
                canonicalAllocatedByBucketIndex[indices[0]] += excess;
            }
        }

        var availability = new List<WaterSaltInventoryAvailability>();
        foreach (
            var saltGroup in rawBuckets
                .Select((bucket, index) => (bucket, index))
                .GroupBy(x => x.bucket.SaltType)
                .OrderBy(g => (int)g.Key)
        )
        {
            decimal totalOnHand = 0m;
            decimal totalReserved = 0m;
            decimal totalFree = 0m;
            var packageIds = new List<Guid>();

            foreach (var item in saltGroup)
            {
                var b = item.bucket;
                var canonAlloc = canonicalAllocatedByBucketIndex[item.index];
                packageIds.AddRange(b.PackageIds);
                totalOnHand += b.OnHand;
                totalReserved += b.PkgReserved + canonAlloc;
                totalFree += Math.Max(0m, b.BucketPkgFree - canonAlloc);
            }

            availability.Add(
                new WaterSaltInventoryAvailability(
                    saltGroup.Key,
                    Math.Round(totalOnHand, 6, MidpointRounding.AwayFromZero),
                    Math.Round(totalReserved, 6, MidpointRounding.AwayFromZero),
                    Math.Round(totalFree, 6, MidpointRounding.AwayFromZero),
                    packageIds
                )
            );
        }

        issues.Sort((a, b) => a.InventoryItemId.CompareTo(b.InventoryItemId));
        return (availability, issues);
    }

    private static bool TryClassifyByMetadata(
        WaterSaltInventoryPackageRecord package,
        out SaltType? saltType,
        out string? issueCode,
        out string? issueMessage
    )
    {
        var combined = string.Join(
                " ",
                new[] { package.CanonicalName, package.OriginalName, package.Form }.Where(s =>
                    !string.IsNullOrWhiteSpace(s)
                )
            )
            .ToLowerInvariant();

        if (string.IsNullOrWhiteSpace(combined))
        {
            saltType = null;
            issueCode = null;
            issueMessage = null;
            return false;
        }

        if (
            ContainsAny(
                combined,
                "calcium chloride",
                "cacl2",
                "хлорид кальция",
                "хлористый кальций"
            )
        )
        {
            var isMassFraction = string.Equals(
                package.ConcentrationBasis,
                "MassFraction",
                StringComparison.OrdinalIgnoreCase
            );

            if (
                ContainsAny(combined, "anhydrous", "безводн")
                || (isMassFraction && package.ConcentrationPercent is >= 94m)
            )
            {
                saltType = SaltType.CalciumChlorideAnhydrous;
                issueCode = null;
                issueMessage = null;
                return true;
            }

            if (
                ContainsAny(combined, "dihydrate", "дигидрат", "2h2o")
                || (isMassFraction && package.ConcentrationPercent is >= 70m and <= 82m)
            )
            {
                saltType = SaltType.CalciumChlorideDihydrate;
                issueCode = null;
                issueMessage = null;
                return true;
            }

            saltType = null;
            issueCode = "AmbiguousSaltForm";
            issueMessage = string.Create(
                CultureInfo.InvariantCulture,
                $"Package '{package.OriginalName}' appears to be calcium chloride, but neither dihydrate nor anhydrous form is confirmed; specify Form/ConcentrationPercent or provide an explicit InventorySaltBinding."
            );
            return false;
        }

        if (ContainsAny(combined, "gypsum", "calcium sulfate", "caso4", "гипс", "сульфат кальция"))
        {
            saltType = SaltType.Gypsum;
            issueCode = null;
            issueMessage = null;
            return true;
        }

        if (
            ContainsAny(
                combined,
                "epsom",
                "magnesium sulfate",
                "mgso4",
                "английская соль",
                "сульфат магния"
            )
        )
        {
            saltType = SaltType.EpsomSalt;
            issueCode = null;
            issueMessage = null;
            return true;
        }

        if (
            ContainsAny(
                combined,
                "baking soda",
                "sodium bicarbonate",
                "nahco3",
                "пищевая сода",
                "бикарбонат натрия",
                "гидрокарбонат натрия"
            )
        )
        {
            saltType = SaltType.BakingSoda;
            issueCode = null;
            issueMessage = null;
            return true;
        }

        if (
            ContainsAny(
                combined,
                "table salt",
                "sodium chloride",
                "nacl",
                "non-iodized salt",
                "canning salt",
                "поваренная соль",
                "хлорид натрия"
            )
        )
        {
            saltType = SaltType.TableSalt;
            issueCode = null;
            issueMessage = null;
            return true;
        }

        if (
            ContainsAny(combined, "chalk", "calcium carbonate", "caco3", "карбонат кальция")
            || ContainsWholeToken(combined, "мел")
        )
        {
            saltType = SaltType.Chalk;
            issueCode = null;
            issueMessage = null;
            return true;
        }

        if (
            ContainsAny(
                combined,
                "slaked lime",
                "pickling lime",
                "calcium hydroxide",
                "ca(oh)2",
                "гашеная известь",
                "гашёная известь",
                "гидроксид кальция"
            )
        )
        {
            saltType = SaltType.SlakedLime;
            issueCode = null;
            issueMessage = null;
            return true;
        }

        saltType = null;
        issueCode = null;
        issueMessage = null;
        return false;
    }

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (var needle in needles)
        {
            if (haystack.Contains(needle, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsWholeToken(string haystack, string token)
    {
        var startIndex = 0;
        while (startIndex < haystack.Length)
        {
            var found = haystack.IndexOf(token, startIndex, StringComparison.Ordinal);
            if (found < 0)
            {
                return false;
            }

            var beforeOk = found == 0 || !char.IsLetterOrDigit(haystack[found - 1]);
            var end = found + token.Length;
            var afterOk = end >= haystack.Length || !char.IsLetterOrDigit(haystack[end]);
            if (beforeOk && afterOk)
            {
                return true;
            }

            startIndex = found + token.Length;
        }

        return false;
    }
}
