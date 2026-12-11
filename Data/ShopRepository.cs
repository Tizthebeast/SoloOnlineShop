using Npgsql;
using ShopSite.Models;

namespace ShopSite.Data;

/// <summary>All database access lives here. Queries are parameterized raw SQL; no EF Core.</summary>
public sealed class ShopRepository(NpgsqlDataSource dataSource)
{
    public async Task<IReadOnlyList<Product>> SearchProductsAsync(string? search, string? category, string? sort)
    {
        // Sort values are selected from this whitelist; user input is never interpolated into SQL.
        var orderBy = sort switch
        {
            "name" => "p.name ASC",
            "price-low" => "p.price ASC, p.name ASC",
            "price-high" => "p.price DESC, p.name ASC",
            "rating" => "COALESCE(rv.average_rating, 0) DESC, p.name ASC",
            "popular" => "p.sales_count DESC, p.name ASC",
            _ => "p.created_at DESC, p.id DESC"
        };

        var sql = $@"
            SELECT p.id, p.name, p.description, p.price, p.stock,
                   c.name AS category, b.name AS brand,
                   COALESCE(rv.average_rating, 0)::numeric(3,2) AS rating,
                   COALESCE(rv.review_count, 0)::int AS review_count,
                   p.sales_count, p.created_at, p.image_url
            FROM products AS p
            INNER JOIN categories AS c ON c.id = p.category_id
            INNER JOIN brands AS b ON b.id = p.brand_id
            LEFT JOIN (
                SELECT product_id, AVG(rating)::numeric(3,2) AS average_rating,
                       COUNT(*)::int AS review_count
                FROM product_reviews
                GROUP BY product_id
            ) AS rv ON rv.product_id = p.id
            WHERE (@search = '' OR p.name ILIKE '%' || @search || '%'
                   OR p.description ILIKE '%' || @search || '%'
                   OR b.name ILIKE '%' || @search || '%'
                   OR c.name ILIKE '%' || @search || '%')
              AND (@category = '' OR c.name = @category)
            ORDER BY {orderBy};";

        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("search", (object?)search?.Trim() ?? "");
        cmd.Parameters.AddWithValue("category", (object?)category ?? "");
        await using var reader = await cmd.ExecuteReaderAsync();
        var products = new List<Product>();
        while (await reader.ReadAsync()) products.Add(ReadProduct(reader));
        return products;
    }

    public async Task<IReadOnlyList<string>> GetCategoriesAsync()
    {
        const string sql = "SELECT name FROM categories ORDER BY name;";
        await using var cmd = dataSource.CreateCommand(sql);
        await using var reader = await cmd.ExecuteReaderAsync();
        var result = new List<string>();
        while (await reader.ReadAsync()) result.Add(reader.GetString(0));
        return result;
    }

    public async Task<int> GetCartCountAsync(Guid cartId)
    {
        const string sql = @"SELECT COALESCE(SUM(ci.quantity), 0)::int
            FROM carts AS ca LEFT JOIN cart_items AS ci ON ci.cart_id = ca.id
            WHERE ca.id = @cartId;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("cartId", cartId);
        return (int)(await cmd.ExecuteScalarAsync() ?? 0);
    }

    public async Task<CartViewModel> GetCartAsync(Guid cartId)
    {
        // Cart read joins cart, cart_items, products, categories and brands.
        const string sql = @"SELECT p.id, p.name, b.name AS brand, c.name AS category,
                p.image_url, ci.unit_price, ci.quantity
            FROM carts AS ca
            INNER JOIN cart_items AS ci ON ci.cart_id = ca.id
            INNER JOIN products AS p ON p.id = ci.product_id
            INNER JOIN categories AS c ON c.id = p.category_id
            INNER JOIN brands AS b ON b.id = p.brand_id
            WHERE ca.id = @cartId
            ORDER BY p.name;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("cartId", cartId);
        await using var reader = await cmd.ExecuteReaderAsync();
        var items = new List<CartLine>();
        while (await reader.ReadAsync())
        {
            items.Add(new CartLine
            {
                ProductId = reader.GetInt32(0), Name = reader.GetString(1),
                Brand = reader.GetString(2), Category = reader.GetString(3),
                ImageUrl = reader.GetString(4), UnitPrice = reader.GetDecimal(5),
                Quantity = reader.GetInt32(6)
            });
        }
        return new CartViewModel { Items = items };
    }

    public async Task AddToCartAsync(Guid cartId, int productId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            // Atomic stock decrement prevents two requests from buying the same final unit.
            const string stockSql = @"UPDATE products SET stock = stock - 1, sales_count = sales_count + 1
                WHERE id = @productId AND stock > 0 RETURNING price;";
            await using var stockCmd = new NpgsqlCommand(stockSql, connection, transaction);
            stockCmd.Parameters.AddWithValue("productId", productId);
            var priceResult = await stockCmd.ExecuteScalarAsync();
            if (priceResult is null)
                throw new InvalidOperationException("This product is out of stock or no longer exists.");
            var price = (decimal)priceResult;

            const string cartSql = @"INSERT INTO carts (id) VALUES (@cartId)
                ON CONFLICT (id) DO NOTHING;";
            await using (var cartCmd = new NpgsqlCommand(cartSql, connection, transaction))
            {
                cartCmd.Parameters.AddWithValue("cartId", cartId);
                await cartCmd.ExecuteNonQueryAsync();
            }

            const string itemSql = @"INSERT INTO cart_items (cart_id, product_id, quantity, unit_price)
                VALUES (@cartId, @productId, 1, @price)
                ON CONFLICT (cart_id, product_id)
                DO UPDATE SET quantity = cart_items.quantity + 1;";
            await using (var itemCmd = new NpgsqlCommand(itemSql, connection, transaction))
            {
                itemCmd.Parameters.AddWithValue("cartId", cartId);
                itemCmd.Parameters.AddWithValue("productId", productId);
                itemCmd.Parameters.AddWithValue("price", price);
                await itemCmd.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task RemoveOneFromCartAsync(Guid cartId, int productId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            const string lockSql = @"SELECT quantity FROM cart_items
                WHERE cart_id = @cartId AND product_id = @productId FOR UPDATE;";
            await using (var lockCmd = new NpgsqlCommand(lockSql, connection, transaction))
            {
                lockCmd.Parameters.AddWithValue("cartId", cartId);
                lockCmd.Parameters.AddWithValue("productId", productId);
                var result = await lockCmd.ExecuteScalarAsync();
                if (result is null) { await transaction.CommitAsync(); return; }
            }

            const string updateSql = @"UPDATE cart_items SET quantity = quantity - 1
                WHERE cart_id = @cartId AND product_id = @productId AND quantity > 1;";
            await using (var updateCmd = new NpgsqlCommand(updateSql, connection, transaction))
            {
                updateCmd.Parameters.AddWithValue("cartId", cartId);
                updateCmd.Parameters.AddWithValue("productId", productId);
                var changed = await updateCmd.ExecuteNonQueryAsync();
                if (changed == 0)
                {
                    const string deleteSql = "DELETE FROM cart_items WHERE cart_id = @cartId AND product_id = @productId;";
                    await using var deleteCmd = new NpgsqlCommand(deleteSql, connection, transaction);
                    deleteCmd.Parameters.AddWithValue("cartId", cartId);
                    deleteCmd.Parameters.AddWithValue("productId", productId);
                    await deleteCmd.ExecuteNonQueryAsync();
                }
            }
            const string restoreSql = "UPDATE products SET stock = stock + 1, sales_count = GREATEST(sales_count - 1, 0) WHERE id = @productId;";
            await using (var restoreCmd = new NpgsqlCommand(restoreSql, connection, transaction))
            {
                restoreCmd.Parameters.AddWithValue("productId", productId);
                await restoreCmd.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    public async Task<int> CheckoutAsync(Guid cartId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            const string orderSql = @"INSERT INTO orders (cart_id, total_amount)
                SELECT @cartId, COALESCE(SUM(quantity * unit_price), 0)
                FROM cart_items WHERE cart_id = @cartId
                HAVING COUNT(*) > 0 RETURNING id;";
            int orderId;
            await using (var orderCmd = new NpgsqlCommand(orderSql, connection, transaction))
            {
                orderCmd.Parameters.AddWithValue("cartId", cartId);
                var result = await orderCmd.ExecuteScalarAsync();
                if (result is null) throw new InvalidOperationException("Your cart is empty.");
                orderId = (int)result;
            }

            const string orderItemsSql = @"INSERT INTO order_items (order_id, product_id, product_name, quantity, unit_price)
                SELECT @orderId, ci.product_id, p.name, ci.quantity, ci.unit_price
                FROM cart_items AS ci INNER JOIN products AS p ON p.id = ci.product_id
                WHERE ci.cart_id = @cartId;";
            await using (var itemsCmd = new NpgsqlCommand(orderItemsSql, connection, transaction))
            {
                itemsCmd.Parameters.AddWithValue("orderId", orderId);
                itemsCmd.Parameters.AddWithValue("cartId", cartId);
                await itemsCmd.ExecuteNonQueryAsync();
            }
            await using (var clearCmd = new NpgsqlCommand("DELETE FROM cart_items WHERE cart_id = @cartId;", connection, transaction))
            {
                clearCmd.Parameters.AddWithValue("cartId", cartId);
                await clearCmd.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
            return orderId;
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    private static Product ReadProduct(NpgsqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0), Name = reader.GetString(1), Description = reader.GetString(2),
        Price = reader.GetDecimal(3), Stock = reader.GetInt32(4), Category = reader.GetString(5),
        Brand = reader.GetString(6), Rating = reader.GetDecimal(7), ReviewCount = reader.GetInt32(8),
        SalesCount = reader.GetInt32(9), CreatedAt = reader.GetDateTime(10), ImageUrl = reader.GetString(11)
    };
}
