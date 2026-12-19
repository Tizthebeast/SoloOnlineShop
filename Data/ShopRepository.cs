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

    public async Task AddToCartAsync(Guid cartId, int productId, int? userId = null)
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

            const string cartSql = @"INSERT INTO carts (id, user_id) VALUES (@cartId, @userId::int)
                ON CONFLICT (id) DO NOTHING;";
            await using (var cartCmd = new NpgsqlCommand(cartSql, connection, transaction))
            {
                cartCmd.Parameters.AddWithValue("cartId", cartId);
                cartCmd.Parameters.AddWithValue("userId", (object?)userId ?? DBNull.Value);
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

    /// <summary>
    /// Turns the customer's cart into a Placed order. The cart must belong to the user.
    /// Delivery address and phone are copied into the order so later profile edits cannot change it.
    /// </summary>
    public async Task<int> CheckoutAsync(Guid cartId, int userId, string phone, string address)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            const string orderSql = @"INSERT INTO orders (cart_id, user_id, total_amount, status, delivery_address, phone)
                SELECT @cartId, @userId, COALESCE(SUM(ci.quantity * ci.unit_price), 0), 'Placed', @address, @phone
                FROM cart_items AS ci
                WHERE ci.cart_id = @cartId
                  AND EXISTS (SELECT 1 FROM carts AS c WHERE c.id = ci.cart_id AND c.user_id = @userId)
                HAVING COUNT(*) > 0 RETURNING id;";
            int orderId;
            await using (var orderCmd = new NpgsqlCommand(orderSql, connection, transaction))
            {
                orderCmd.Parameters.AddWithValue("cartId", cartId);
                orderCmd.Parameters.AddWithValue("userId", userId);
                orderCmd.Parameters.AddWithValue("address", address);
                orderCmd.Parameters.AddWithValue("phone", phone);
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

            // Remember the details for next time.
            const string profileSql = @"UPDATE users SET phone = @phone WHERE id = @userId;
                INSERT INTO customer_profiles (user_id, delivery_address) VALUES (@userId, @address)
                ON CONFLICT (user_id) DO UPDATE SET delivery_address = EXCLUDED.delivery_address;";
            await using (var profileCmd = new NpgsqlCommand(profileSql, connection, transaction))
            {
                profileCmd.Parameters.AddWithValue("userId", userId);
                profileCmd.Parameters.AddWithValue("phone", phone);
                profileCmd.Parameters.AddWithValue("address", address);
                await profileCmd.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
            return orderId;
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    /// <summary>The most recent cart a logged-in customer owns (used if the browser session was lost).</summary>
    public async Task<Guid?> FindLatestCartIdAsync(int userId)
    {
        const string sql = "SELECT id FROM carts WHERE user_id = @userId ORDER BY created_at DESC LIMIT 1;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("userId", userId);
        return await cmd.ExecuteScalarAsync() as Guid?;
    }

    /// <summary>
    /// Called at login/registration. The guest cart of this browser session becomes the user's cart,
    /// and any carts the user already owned from earlier sessions are merged into it.
    /// Stock is already reserved for every cart item, so no stock changes are needed.
    /// </summary>
    public async Task AttachCartToUserAsync(Guid sessionCartId, int userId)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            const string upsertSql = @"INSERT INTO carts (id, user_id) VALUES (@cartId, @userId)
                ON CONFLICT (id) DO UPDATE SET user_id = EXCLUDED.user_id;";
            await using (var upsertCmd = new NpgsqlCommand(upsertSql, connection, transaction))
            {
                upsertCmd.Parameters.AddWithValue("cartId", sessionCartId);
                upsertCmd.Parameters.AddWithValue("userId", userId);
                await upsertCmd.ExecuteNonQueryAsync();
            }

            const string mergeSql = @"INSERT INTO cart_items (cart_id, product_id, quantity, unit_price)
                SELECT @cartId, ci.product_id, SUM(ci.quantity)::int, MAX(ci.unit_price)
                FROM cart_items AS ci INNER JOIN carts AS c ON c.id = ci.cart_id
                WHERE c.user_id = @userId AND c.id <> @cartId
                GROUP BY ci.product_id
                ON CONFLICT (cart_id, product_id)
                DO UPDATE SET quantity = cart_items.quantity + EXCLUDED.quantity;";
            await using (var mergeCmd = new NpgsqlCommand(mergeSql, connection, transaction))
            {
                mergeCmd.Parameters.AddWithValue("cartId", sessionCartId);
                mergeCmd.Parameters.AddWithValue("userId", userId);
                await mergeCmd.ExecuteNonQueryAsync();
            }

            // cart_items of the old carts are removed by ON DELETE CASCADE.
            const string deleteSql = "DELETE FROM carts WHERE user_id = @userId AND id <> @cartId;";
            await using (var deleteCmd = new NpgsqlCommand(deleteSql, connection, transaction))
            {
                deleteCmd.Parameters.AddWithValue("cartId", sessionCartId);
                deleteCmd.Parameters.AddWithValue("userId", userId);
                await deleteCmd.ExecuteNonQueryAsync();
            }
            await transaction.CommitAsync();
        }
        catch { await transaction.RollbackAsync(); throw; }
    }

    public async Task<IReadOnlyList<Option>> GetCategoryOptionsAsync() =>
        await GetOptionsAsync("SELECT id, name FROM categories ORDER BY name;");

    public async Task<IReadOnlyList<Option>> GetBrandOptionsAsync() =>
        await GetOptionsAsync("SELECT id, name FROM brands ORDER BY name;");

    /// <summary>Manager action: adds a new product to the shop catalogue.</summary>
    public async Task<int> AddProductAsync(NewProduct product)
    {
        const string sql = @"INSERT INTO products (category_id, brand_id, name, description, price, stock, image_url)
            VALUES (@categoryId, @brandId, @name, @description, @price, @stock, @imageUrl) RETURNING id;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("categoryId", product.CategoryId);
        cmd.Parameters.AddWithValue("brandId", product.BrandId);
        cmd.Parameters.AddWithValue("name", product.Name.Trim());
        cmd.Parameters.AddWithValue("description", product.Description.Trim());
        cmd.Parameters.AddWithValue("price", product.Price);
        cmd.Parameters.AddWithValue("stock", product.Stock);
        cmd.Parameters.AddWithValue("imageUrl", product.ImageUrl);
        return (int)(await cmd.ExecuteScalarAsync())!;
    }

    private async Task<IReadOnlyList<Option>> GetOptionsAsync(string sql)
    {
        await using var cmd = dataSource.CreateCommand(sql);
        await using var reader = await cmd.ExecuteReaderAsync();
        var options = new List<Option>();
        while (await reader.ReadAsync()) options.Add(new Option(reader.GetInt32(0), reader.GetString(1)));
        return options;
    }

    private static Product ReadProduct(NpgsqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0), Name = reader.GetString(1), Description = reader.GetString(2),
        Price = reader.GetDecimal(3), Stock = reader.GetInt32(4), Category = reader.GetString(5),
        Brand = reader.GetString(6), Rating = reader.GetDecimal(7), ReviewCount = reader.GetInt32(8),
        SalesCount = reader.GetInt32(9), CreatedAt = reader.GetDateTime(10), ImageUrl = reader.GetString(11)
    };
}
