namespace KohiLink.Domain.Fleet;

public sealed class Vehicle
{
    public Guid Id { get; private set; }
    public string Registration { get; private set; }
    public decimal MaxLoadKg { get; private set; }
    public decimal CargoVolumeM3 { get; private set; }
    public bool IsAvailable { get; private set; }

    private Vehicle()
    {
        Registration = string.Empty;
    }

    public Vehicle(
        string registration,
        decimal maxLoadKg,
        decimal cargoVolumeM3,
        bool isAvailable = true)
    {
        Id = Guid.NewGuid();
        Registration = registration;
        MaxLoadKg = maxLoadKg;
        CargoVolumeM3 = cargoVolumeM3;
        IsAvailable = isAvailable;
    }

    public void UpdateDetails(
        string registration,
        decimal maxLoadKg,
        decimal cargoVolumeM3,
        bool isAvailable)
    {
        Registration = registration;
        MaxLoadKg = maxLoadKg;
        CargoVolumeM3 = cargoVolumeM3;
        IsAvailable = isAvailable;
    }
}
