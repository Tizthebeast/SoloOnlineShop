using Microsoft.AspNetCore.Identity;
using Npgsql;
using ShopSite.Models;

namespace ShopSite.Data;

/// <summary>Users, roles and profiles. Raw parameterized SQL, like the rest of the app.</summary>
public sealed class UserRepository(NpgsqlDataSource dataSource)
{
    private const string UserSelect = @"SELECT u.id, u.email, u.password_hash, u.role, u.name, u.phone, m.access_level
        FROM users AS u
        LEFT JOIN manager_profiles AS m ON m.user_id = u.id";

    public async Task<AppUser?> FindByEmailAsync(string email)
    {
        await using var cmd = dataSource.CreateCommand(UserSelect + " WHERE LOWER(u.email) = LOWER(@email);");
        cmd.Parameters.AddWithValue("email", email.Trim());
        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? ReadUser(reader) : null;
    }

    /// <summary>Creates the user and the role-specific profile row in one transaction.</summary>
    public async Task<int> CreateUserAsync(AppUser user, string? deliveryAddress = null, int accessLevel = 1)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        try
        {
            const string userSql = @"INSERT INTO users (email, password_hash, role, name, phone)
                VALUES (@email, @hash, @role, @name, @phone) RETURNING id;";
            int userId;
            await using (var userCmd = new NpgsqlCommand(userSql, connection, transaction))
            {
                userCmd.Parameters.AddWithValue("email", user.Email.Trim());
                userCmd.Parameters.AddWithValue("hash", user.PasswordHash);
                userCmd.Parameters.AddWithValue("role", user.Role);
                userCmd.Parameters.AddWithValue("name", user.Name.Trim());
                userCmd.Parameters.AddWithValue("phone", user.Phone.Trim());
                userId = (int)(await userCmd.ExecuteScalarAsync())!;
            }

            if (user.Role == Roles.Manager)
            {
                await using var profileCmd = new NpgsqlCommand(
                    "INSERT INTO manager_profiles (user_id, access_level) VALUES (@id, @level);", connection, transaction);
                profileCmd.Parameters.AddWithValue("id", userId);
                profileCmd.Parameters.AddWithValue("level", accessLevel);
                await profileCmd.ExecuteNonQueryAsync();
            }
            else
            {
                await using var profileCmd = new NpgsqlCommand(
                    "INSERT INTO customer_profiles (user_id, delivery_address) VALUES (@id, @address);", connection, transaction);
                profileCmd.Parameters.AddWithValue("id", userId);
                profileCmd.Parameters.AddWithValue("address", deliveryAddress ?? "");
                await profileCmd.ExecuteNonQueryAsync();
            }

            await transaction.CommitAsync();
            return userId;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            await transaction.RollbackAsync();
            throw new InvalidOperationException("An account with this email already exists.");
        }
        catch
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    /// <summary>Phone and delivery address used to pre-fill the checkout form.</summary>
    public async Task<(string Phone, string Address)> GetCheckoutDefaultsAsync(int userId)
    {
        const string sql = @"SELECT u.phone, COALESCE(c.delivery_address, '')
            FROM users AS u LEFT JOIN customer_profiles AS c ON c.user_id = u.id
            WHERE u.id = @id;";
        await using var cmd = dataSource.CreateCommand(sql);
        cmd.Parameters.AddWithValue("id", userId);
        await using var reader = await cmd.ExecuteReaderAsync();
        return await reader.ReadAsync() ? (reader.GetString(0), reader.GetString(1)) : ("", "");
    }

    /// <summary>Creates the first manager if no user with this email exists. Returns true if created.</summary>
    public async Task<bool> EnsureManagerAsync(string email, string password, string name, IPasswordHasher<AppUser> hasher)
    {
        if (await FindByEmailAsync(email) is not null) return false;
        var manager = new AppUser { Email = email, Role = Roles.Manager, Name = name, Phone = "-" };
        manager.PasswordHash = hasher.HashPassword(manager, password);
        await CreateUserAsync(manager, accessLevel: 1);
        return true;
    }

    private static AppUser ReadUser(NpgsqlDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Email = reader.GetString(1),
        PasswordHash = reader.GetString(2),
        Role = reader.GetString(3),
        Name = reader.GetString(4),
        Phone = reader.GetString(5),
        AccessLevel = reader.IsDBNull(6) ? null : reader.GetInt32(6)
    };
}
