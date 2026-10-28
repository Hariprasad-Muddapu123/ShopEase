using Microsoft.EntityFrameworkCore;
using ShopEase.Data;
using ShopEase.Models;
using ShopEase.Repositories.Interfaces;

namespace ShopEase.Repositories;

public class SavedAddressRepository(
    ApplicationDbContext context) : ISavedAddressRepository
{
    private readonly ApplicationDbContext _context = context;

    public Task<List<SavedAddress>> GetByUserIdAsync(string userId)
    {
        return _context.SavedAddresses
            .AsNoTracking()
            .Where(address => address.UserId == userId)
            .OrderByDescending(address => address.IsDefault)
            .ThenBy(address => address.Label)
            .ToListAsync();
    }

    public Task<SavedAddress?> GetDefaultByUserIdAsync(string userId)
    {
        return _context.SavedAddresses
            .AsNoTracking()
            .FirstOrDefaultAsync(address =>
                address.UserId == userId && address.IsDefault);
    }

    public Task<SavedAddress?> GetByIdAndUserIdAsync(int id, string userId)
    {
        return _context.SavedAddresses
            .AsNoTracking()
            .FirstOrDefaultAsync(address =>
                address.Id == id && address.UserId == userId);
    }

    public Task<SavedAddress?> GetForUpdateAsync(int id, string userId)
    {
        return _context.SavedAddresses
            .FirstOrDefaultAsync(address =>
                address.Id == id && address.UserId == userId);
    }

    public Task<List<SavedAddress>> GetForUpdateByUserIdAsync(string userId)
    {
        return _context.SavedAddresses
            .Where(address => address.UserId == userId)
            .OrderBy(address => address.Id)
            .ToListAsync();
    }

    public async Task ClearDefaultAsync(string userId)
    {
        var defaultAddresses = await _context.SavedAddresses
            .Where(address => address.UserId == userId && address.IsDefault)
            .ToListAsync();

        foreach (var address in defaultAddresses)
        {
            address.IsDefault = false;
        }
    }

    public async Task AddAsync(SavedAddress address)
    {
        await _context.SavedAddresses.AddAsync(address);
    }

    public void Remove(SavedAddress address)
    {
        _context.SavedAddresses.Remove(address);
    }
}
