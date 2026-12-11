using Framework.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Ordering.DataAccess.Interceptors
{
    /// <summary>
    /// این Interceptor هر Entity تغییرکرده را از طریق Foreign keyها تا ریشه Aggregate دنبال می‌کند
    /// و <c>Version</c> ریشه را یکی زیاد می‌کند؛ پس ردیف ریشه همیشه با <c>WHERE "Version" = @original</c> به‌روز می‌شود.
    /// </summary>
    internal sealed class AggregateVersionInterceptor : SaveChangesInterceptor
    {
        internal const string VersionPropertyName = "Version";
        private const int MaxDepth = 8;

        public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
        {
            if (eventData.Context is not null)
                BumpChangedAggregateVersions(eventData.Context);

            return result;
        }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (eventData.Context is not null)
                BumpChangedAggregateVersions(eventData.Context);

            return ValueTask.FromResult(result);
        }

        internal static void BumpChangedAggregateVersions(DbContext context)
        {
            // Interceptor قبل از DetectChanges داخلی SaveChanges اجرا می‌شود؛ بدون این، تغییرات روی Entityها هنوز دیده نمی‌شوند.
            context.ChangeTracker.DetectChanges();

            var entries = context.ChangeTracker.Entries().ToList();
            var touchedRoots = new HashSet<EntityEntry>(ReferenceEqualityComparer.Instance);

            foreach (var entry in entries)
            {
                if (entry.State is EntityState.Unchanged or EntityState.Detached)
                    continue;

                var root = FindAggregateRoot(entry, entries, depth: 0);
                if (root is not null && HasVersion(root))
                    touchedRoots.Add(root);
            }

            foreach (var root in touchedRoots)
            {
                var version = root.Property(VersionPropertyName);

                switch (root.State)
                {
                    case EntityState.Added:
                        version.CurrentValue = 1L;
                        break;

                    case EntityState.Deleted:
                        // حذف با همان نسخه اصلی در WHERE چک می‌شود؛ افزایش لازم نیست.
                        break;

                    default:
                        // از OriginalValue حساب می‌شود تا اگر SaveChanges توسط Execution strategy دوباره اجرا شد، دوبار زیاد نشود.
                        version.CurrentValue = (long)version.OriginalValue! + 1;
                        break;
                }
            }
        }

        private static bool HasVersion(EntityEntry root)
        {
            var property = root.Metadata.FindProperty(VersionPropertyName);
            return property is not null && property.IsConcurrencyToken && property.ClrType == typeof(long);
        }

        private static EntityEntry? FindAggregateRoot(EntityEntry entry, IReadOnlyList<EntityEntry> entries, int depth)
        {
            if (entry.Entity is IAggregateRoot)
                return entry;

            if (depth >= MaxDepth)
                return null;

            // آیتم حذف‌شده دیگر در Collection ریشه نیست؛ پس مسیر Navigation کافی نیست و از مقدار FK استفاده می‌شود.
            var useOriginal = entry.State == EntityState.Deleted;

            foreach (var foreignKey in entry.Metadata.GetForeignKeys())
            {
                // فقط Entityای جزء Aggregate است که والدش به آن Navigation دارد (مثل Order.Items یا Owned typeها).
                // FK بدون Navigation از والد (مثل IdempotencyRecord → Orders) فقط ارجاع است و Version سفارش را عوض نمی‌کند.
                if (foreignKey.PrincipalToDependent is null)
                    continue;

                var keyValues = foreignKey.Properties
                    .Select(p => useOriginal ? entry.OriginalValues[p] : entry.CurrentValues[p])
                    .ToArray();

                if (keyValues.Any(v => v is null))
                    continue;

                var principal = FindTrackedPrincipal(foreignKey, keyValues, entries);
                if (principal is null)
                    continue;

                var root = FindAggregateRoot(principal, entries, depth + 1);
                if (root is not null)
                    return root;
            }

            return null;
        }

        private static EntityEntry? FindTrackedPrincipal(IForeignKey foreignKey, object?[] keyValues, IReadOnlyList<EntityEntry> entries)
        {
            var principalKey = foreignKey.PrincipalKey.Properties;

            foreach (var candidate in entries)
            {
                if (!foreignKey.PrincipalEntityType.IsAssignableFrom(candidate.Metadata))
                    continue;

                var matches = true;
                for (var i = 0; i < principalKey.Count && matches; i++)
                {
                    var candidateValue = candidate.State == EntityState.Deleted
                        ? candidate.OriginalValues[principalKey[i]]
                        : candidate.CurrentValues[principalKey[i]];

                    matches = Equals(candidateValue, keyValues[i]);
                }

                if (matches)
                    return candidate;
            }

            return null;
        }
    }
}
