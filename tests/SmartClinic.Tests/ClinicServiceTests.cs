using SmartClinic.Application;
using SmartClinic.Domain;
using SmartClinic.Infrastructure;

namespace SmartClinic.Tests;

public sealed class ClinicServiceTests
{
    [Fact]
    public async Task ConcurrentBookingsForSameSlot_OnlyOneAppointmentIsConfirmed()
    {
        var repository = new DemoClinicRepository();
        var service = new ClinicService(repository);
        var now = DateTimeOffset.UtcNow;
        var clinicId = DemoIds.ClinicAtlas;
        var doctorId = DemoIds.DoctorAtlas;
        var date = DateOnly.FromDateTime(now.AddDays(1).Date);
        var slot = service.GetAvailableSlots(clinicId, doctorId, date, now).First();

        var attempts = Enumerable.Range(0, 2).Select(index => Task.Run(() =>
        {
            try
            {
                service.CreateAppointment(clinicId, new CreateAppointmentCommand(
                    $"Patient{index}", "Test", $"+21260000000{index}", "fr", doctorId, slot.StartAt), now);
                return true;
            }
            catch (InvalidOperationException)
            {
                return false;
            }
        }));

        var results = await Task.WhenAll(attempts);

        Assert.Single(results, result => result);
        Assert.Single(repository.GetAppointments(clinicId),
            item => item.StartAt == slot.StartAt && item.Status == AppointmentStatus.Confirmed);
    }

    [Fact]
    public void DoctorAndAppointmentQueries_AreScopedToSelectedClinic()
    {
        var service = new ClinicService(new DemoClinicRepository());

        Assert.Throws<KeyNotFoundException>(() => service.GetDoctors(Guid.NewGuid()));
        Assert.Throws<KeyNotFoundException>(() =>
            service.GetAvailableSlots(DemoIds.ClinicAtlas, DemoIds.DoctorRiad,
                DateOnly.FromDateTime(DateTime.UtcNow.AddDays(1)), DateTimeOffset.UtcNow));
    }

    [Fact]
    public void AdjacentSlots_CanBothBeBooked()
    {
        var repository = new DemoClinicRepository();
        var service = new ClinicService(repository);
        var now = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero);
        var date = new DateOnly(2026, 11, 19);
        var slots = service.GetAvailableSlots(DemoIds.ClinicAtlas, DemoIds.DoctorAtlas, date, now).ToArray();

        Assert.True(slots.Length >= 2);

        var first = service.CreateAppointment(DemoIds.ClinicAtlas, new CreateAppointmentCommand(
            "Premier", "Patient", "+212600000101", "fr", DemoIds.DoctorAtlas, slots[0].StartAt), now);
        var second = service.CreateAppointment(DemoIds.ClinicAtlas, new CreateAppointmentCommand(
            "Deuxieme", "Patient", "+212600000102", "fr", DemoIds.DoctorAtlas, slots[1].StartAt), now);

        Assert.NotEqual(first.Appointment.Id, second.Appointment.Id);
    }

    [Fact]
    public void AppointmentActions_CannotBeAppliedAcrossClinicBoundary()
    {
        var service = new ClinicService(new DemoClinicRepository());
        var appointment = service.GetAppointments(DemoIds.ClinicAtlas).First();

        Assert.Throws<KeyNotFoundException>(() =>
            service.StartConsultation(DemoIds.ClinicRiad, appointment.Id, DateTimeOffset.UtcNow));
    }

    [Fact]
    public void AvailableSlots_UseCasablancaLocalTimeAndOffset()
    {
        var service = new ClinicService(new DemoClinicRepository());
        var clinicTimeZone = TimeZoneInfo.FindSystemTimeZoneById("Morocco Standard Time");
        var now = new DateTimeOffset(2026, 11, 18, 8, 0, 0, TimeSpan.Zero);
        var slots = service.GetAvailableSlots(
            DemoIds.ClinicAtlas,
            DemoIds.DoctorAtlas,
            new DateOnly(2026, 11, 19),
            now);

        Assert.NotEmpty(slots);
        Assert.Equal(new TimeOnly(9, 0), TimeOnly.FromDateTime(slots[0].StartAt.DateTime));
        Assert.Equal(clinicTimeZone.GetUtcOffset(new DateTime(2026, 11, 19, 9, 0, 0)), slots[0].StartAt.Offset);
    }
}
