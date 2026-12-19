using Npgsql;
using ShopSite.Models;

namespace ShopSite.Data;

/// <summary>Reading orders and moving them through the workflow (Placed -> Confirmed -> Delivered / Cancelled).</summary>
public sealed class OrderRepository(NpgsqlDataSource dataSource)
{
    /// <summary>A customer only ever receives their own orders.</summary>
    public Task<List<OrderSummary>> GetOrdersForCustomerAsync(int userId) => QueryOrdersAsync(userId, null);

    /// <summary>Manager view: every customer's orders, optionally filtered by status.</summary>
    public Task<List<OrderSummary>> GetOrdersForManagerAsync(string? status) => QueryOrdersAsync(null, status);

    public async Task<Dictionary<string, int>> GetOrderCountsAsync()
    {
        const string sql = "SELECT status, COUNT(*)::int FROM orders GROUP BY status;";
        await using var cmd = dataSource.CreateCommand(sql);
        await using var reader = await cmd.ExecuteReaderAsync();
        var counts = new Dictionary<string, int>();
        while (await reader.ReadAsync()) counts[reader.GetString(0)] = reader.GetInt32(1);
        return counts;
    }

    /// <summary>
    /// The single place where an order changes status. Locks the row, checks the rule in
    /// <see cref="OrderWorkflow"/>, and gives the reserved stock back when an order is cancelled.
    /// Customers pass byManager=false and their id, so they can only touch their own orders.
    /// </summary>
    public async Task MoveOrderAsync(int orderId, string toStatus, bool byManager, int? customerId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            const string lockSql = @"SELECT status FROM orders
                WHERE id = @id AND (@byManager OR user_id = @owner::int) FOR UPDATE;";
            string? current;
            await using (var lockCmd = new NpgsqlCommand(lockSql, connection, transaction))
            {
                lockCmd.Parameters.AddWithValue("id", orderId);
                lockCmd.Parameters.AddWithValue("byManager", byManager);
                lockCmd.Parameters.AddWithValue("owner", (object?)customerId ?? DBNull.Value);
                current = await lockCmd.ExecuteScalarAsync() as string;
            }
            if (current is null) throw new InvalidOperationException("Order not found.");
            if (!OrderWorkflow.CanMove(current, toStatus, byManager))
                throw new InvalidOperationException($"A {current.ToLowerInvariant()} order cannot be changed to {toStatus.ToLowerInvariant()}.");

            await using (var updateCmd = new NpgsqlCommand(
                "UPDATE orders SET status = @status, updated_at = NOW() WHERE id = @id;", connection, transaction))
            {
                updateCmd.Parameters.AddWithValue("status", toStatus);
                updateCmd.Parameters.AddWithValue("id", orderId);
                await updateCmd.ExecuteNonQueryAsync();
            }

            if (toStatus == OrderStatus.Cancelled)
            {
                // Stock was reserved when items entered the cart; a cancelled order returns it.
                const string restoreSql = @"UPDATE products AS p
                    SET stock = p.stock + oi.quantity,
                        sales_count = GREATEST(p.sales_count - oi.quantity, 0)
                    FROM order_items AS oi
                    WHERE oi.order_id = @id AND oi.product_id = p.id;";
                await using var restoreCmd = new NpgsqlCommand(restoreSql, connection, transaction);
                restoreCmd.Parameters.AddWithValue("id", orderId);
                await restoreCmd.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    private async Task<List<OrderSummary>> QueryOrdersAsync(int? userId, string? status)
    {
        const string sql = @"SELECT o.id, o.status, o.total_amount, o.created_at, o.updated_at,
                COALESCE(o.delivery_address, ''), COALESCE(o.phone, ''),
                COALESCE(u.name, ''), COALESCE(u.email, '')
            FROM orders AS o
            LEFT JOIN users AS u ON u.id = o.user_id
            WHERE (@userId::int IS NULL OR o.user_id = @userId::int)
              AND (@status = '' OR o.status = @status)
            ORDER BY o.created_at DESC, o.id DESC;";
        var orders = new List<OrderSummary>();
        await using (var cmd = dataSource.CreateCommand(sql))
        {
            cmd.Parameters.AddWithValue("userId", (object?)userId ?? DBNull.Value);
            cmd.Parameters.AddWithValue("status", status ?? "");
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                orders.Add(new OrderSummary
                {
                    Id = reader.GetInt32(0), Status = reader.GetString(1), Total = reader.GetDecimal(2),
                    CreatedAt = reader.GetDateTime(3), UpdatedAt = reader.GetDateTime(4),
                    DeliveryAddress = reader.GetString(5), Phone = reader.GetString(6),
                    CustomerName = reader.GetString(7), CustomerEmail = reader.GetString(8)
                });
            }
        }
        if (orders.Count == 0) return orders;

        const string itemsSql = @"SELECT order_id, product_name, quantity, unit_price
            FROM order_items WHERE order_id = ANY(@ids) ORDER BY id;";
        var byId = orders.ToDictionary(order => order.Id);
        await using (var itemsCmd = dataSource.CreateCommand(itemsSql))
        {
            itemsCmd.Parameters.AddWithValue("ids", byId.Keys.ToArray());
            await using var reader = await itemsCmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                byId[reader.GetInt32(0)].Items.Add(new OrderItemLine
                {
                    ProductName = reader.GetString(1), Quantity = reader.GetInt32(2), UnitPrice = reader.GetDecimal(3)
                });
            }
        }
        return orders;
    }
}
