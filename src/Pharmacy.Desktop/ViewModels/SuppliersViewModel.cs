using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core.Catalog;
using Pharmacy.Core.Suppliers;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>One company checkbox in the supplier editor's "supplies these companies" list.</summary>
public sealed partial class CompanyCheckItem(ulong id, string name) : ObservableObject
{
    public ulong Id { get; } = id;

    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

/// <summary>One entry in the supply-ledger period filter.</summary>
public sealed record SupplyPeriodOption(SupplyPeriod Value, string Label);

/// <summary>
/// Suppliers and their supply/payment ledger. Port of
/// <c>dashboard/suppliers/index.blade.php</c> (list + create/edit modal, the
/// way <see cref="CompaniesViewModel"/> folds them together) and
/// <c>show.blade.php</c> (detail panel), swapping list/detail the way
/// <see cref="StockInvoicesViewModel"/> does.
///
/// Not ported: uploading a supply's receipt image (the web form posts to
/// Laravel's local disk, which this client cannot reach — a remote receipt
/// URL, the other kind <c>receiptUrl()</c> resolves, still opens fine; see
/// <see cref="SupplierSupplyRow.ReceiptUrl"/>).
/// </summary>
public sealed partial class SuppliersViewModel : ListingViewModel<SupplierRow>
{
    private readonly SupplierService _suppliers;
    private readonly CompanyService _companies;

    public SuppliersViewModel(SupplierService suppliers, CompanyService companies, UserSession session)
    {
        _suppliers = suppliers;
        _companies = companies;

        var user = session.Current;

        CanCreate = user.Can("suppliers.create");
        CanUpdate = user.Can("suppliers.update");
        CanDelete = user.Can("suppliers.delete");

        SortColumn = "name";

        SupplyPeriodOptions =
        [
            new SupplyPeriodOption(SupplyPeriod.All, "All time"),
            new SupplyPeriodOption(SupplyPeriod.Day, "Daily"),
            new SupplyPeriodOption(SupplyPeriod.Week, "Weekly"),
            new SupplyPeriodOption(SupplyPeriod.Month, "Monthly"),
        ];
        SelectedPeriod = SupplyPeriodOptions[0];

        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanUpdate { get; }

    public bool CanDelete { get; }

    protected override string LoadErrorPrefix => "Could not load suppliers.";

    public string NameSortGlyph => SortGlyph("name");

    public string PhoneSortGlyph => SortGlyph("phone");

    public string EmailSortGlyph => SortGlyph("email");

    public string StatusSortGlyph => SortGlyph("status");

    // ── listing hooks ─────────────────────────────────────────

    protected override Task<IReadOnlyList<SupplierRow>> FetchAsync(CancellationToken cancellationToken) =>
        _suppliers.ListAsync(cancellationToken);

    protected override bool Matches(SupplierRow item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.PhoneDisplay.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.EmailDisplay.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<SupplierRow> Sort(
        IEnumerable<SupplierRow> items,
        string column,
        bool descending) => column switch
        {
            "phone" => descending
                ? items.OrderByDescending(i => i.PhoneDisplay, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.PhoneDisplay, StringComparer.OrdinalIgnoreCase),
            "email" => descending
                ? items.OrderByDescending(i => i.EmailDisplay, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.EmailDisplay, StringComparer.OrdinalIgnoreCase),
            "status" => descending
                ? items.OrderByDescending(i => i.IsActive)
                : items.OrderBy(i => i.IsActive),
            _ => descending
                ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(PhoneSortGlyph));
        OnPropertyChanged(nameof(EmailSortGlyph));
        OnPropertyChanged(nameof(StatusSortGlyph));
    }

    private static string? Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static string Rs(decimal value) => "Rs " + value.ToString("N2", CultureInfo.InvariantCulture);

    // ── editor (create/edit) ─────────────────────────────────────

    private ulong? _editingId;
    private bool _companiesLoaded;

    public ObservableCollection<CompanyCheckItem> EditorCompanies { get; } = [];

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorTitle { get; set; } = "New supplier";

    [ObservableProperty]
    public partial string EditorSubmitLabel { get; set; } = "Create supplier";

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorPhone { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorEmail { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorAddress { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorNotes { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool EditorIsActive { get; set; } = true;

    [ObservableProperty]
    public partial string? NameError { get; set; }

    public bool HasNameError => NameError is not null;

    partial void OnNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasNameError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsSaving { get; set; }

    [RelayCommand]
    private void NewSupplier()
    {
        if (!CanCreate)
        {
            return;
        }

        _editingId = null;
        EditorTitle = "New supplier";
        EditorSubmitLabel = "Create supplier";
        EditorName = string.Empty;
        EditorPhone = string.Empty;
        EditorEmail = string.Empty;
        EditorAddress = string.Empty;
        EditorNotes = string.Empty;
        EditorIsActive = true;
        NameError = null;

        _ = OpenEditorAsync(null);
    }

    [RelayCommand]
    private async Task EditAsync(SupplierRow item)
    {
        if (!CanUpdate)
        {
            return;
        }

        try
        {
            var profile = await _suppliers.ProfileAsync(item.Id, Closing);

            if (profile is null)
            {
                ErrorMessage = $"{item.Name} no longer exists.";
                await LoadAsync();

                return;
            }

            _editingId = item.Id;
            EditorTitle = $"Edit {profile.Name}";
            EditorSubmitLabel = "Save changes";
            EditorName = profile.Name;
            EditorPhone = profile.Phone ?? string.Empty;
            EditorEmail = profile.Email ?? string.Empty;
            EditorAddress = profile.Address ?? string.Empty;
            EditorNotes = profile.Notes ?? string.Empty;
            EditorIsActive = profile.IsActive;
            NameError = null;

            await OpenEditorAsync(profile.CompanyIds);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not open {item.Name}. {ex.Message}";
        }
    }

    private async Task OpenEditorAsync(IReadOnlyList<ulong>? selectedCompanyIds)
    {
        if (!_companiesLoaded)
        {
            try
            {
                foreach (var company in await _companies.ListAsync(Closing))
                {
                    EditorCompanies.Add(new CompanyCheckItem(company.Id, company.Name));
                }

                _companiesLoaded = true;
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                ErrorMessage = $"Could not load the companies list. {ex.Message}";
            }
        }

        var selected = selectedCompanyIds?.ToHashSet() ?? [];

        foreach (var item in EditorCompanies)
        {
            item.IsSelected = selected.Contains(item.Id);
        }

        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    private bool CanSave => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        IsSaving = true;
        NameError = null;

        try
        {
            var input = new SupplierInput
            {
                Name = EditorName,
                Phone = Blank(EditorPhone),
                Email = Blank(EditorEmail),
                Address = Blank(EditorAddress),
                Notes = Blank(EditorNotes),
                IsActive = EditorIsActive,
                CompanyIds = EditorCompanies.Where(c => c.IsSelected).Select(c => c.Id).ToList(),
            };

            var editing = _editingId;

            var result = editing is { } id
                ? await _suppliers.UpdateAsync(id, input, Closing)
                : await _suppliers.CreateAsync(input, Closing);

            if (!result.Succeeded)
            {
                NameError = result["name"];

                return;
            }

            StatusMessage = editing is null
                ? $"Created supplier {input.Name.Trim()}."
                : $"Updated supplier {input.Name.Trim()}.";

            IsEditorOpen = false;
            await LoadAsync();

            // The detail panel might be showing the supplier that was just edited.
            if (IsDetailOpen && editing is not null && editing == _detailSupplierId)
            {
                await LoadDetailAsync();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not save the supplier. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    // ── delete supplier confirmation ─────────────────────────────

    private SupplierRow? _deleteTarget;

    [ObservableProperty]
    public partial bool IsDeleteOpen { get; set; }

    [ObservableProperty]
    public partial string DeletePrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDelete(SupplierRow item)
    {
        if (!CanDelete)
        {
            return;
        }

        _deleteTarget = item;
        DeletePrompt = $"Delete {item.Name}?";
        IsDeleteOpen = true;
    }

    [RelayCommand]
    private void CancelDelete()
    {
        _deleteTarget = null;
        IsDeleteOpen = false;
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (_deleteTarget is not { } target)
        {
            return;
        }

        IsDeleteOpen = false;

        try
        {
            var result = await _suppliers.DeleteAsync(target.Id, target.Name, Closing);

            await LoadAsync();

            if (result.Succeeded)
            {
                StatusMessage = $"Deleted supplier {target.Name}.";
            }
            else
            {
                // The supplier still has supply records — the server-side guard refused.
                ErrorMessage = result.Message;
                StatusMessage = null;
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not delete the supplier. {ex.Message}";
        }
        finally
        {
            _deleteTarget = null;
        }
    }

    // ── detail ───────────────────────────────────────────────────

    private ulong? _detailSupplierId;

    /// <summary>Set while the period filter is reset on opening a supplier, so that reset does not itself reload twice.</summary>
    private bool _populating;

    [ObservableProperty]
    public partial bool IsDetailOpen { get; set; }

    [ObservableProperty]
    public partial bool DetailIsLoading { get; set; }

    [ObservableProperty]
    public partial string? DetailError { get; set; }

    public bool HasDetailError => DetailError is not null;

    partial void OnDetailErrorChanged(string? value) => OnPropertyChanged(nameof(HasDetailError));

    [ObservableProperty]
    public partial string DetailName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailStatusLine { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailPhoneDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailEmailDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailAddressDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailCompaniesDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailTotalDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailPaidDisplay { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string DetailRemainingDisplay { get; set; } = string.Empty;

    public ObservableCollection<SupplierSupplyRow> Supplies { get; } = [];

    public bool SuppliesIsEmpty => Supplies.Count == 0;

    public IReadOnlyList<SupplyPeriodOption> SupplyPeriodOptions { get; }

    [ObservableProperty]
    public partial SupplyPeriodOption SelectedPeriod { get; set; }

    partial void OnSelectedPeriodChanged(SupplyPeriodOption value)
    {
        if (!_populating)
        {
            _ = ReloadSuppliesAsync();
        }
    }

    [ObservableProperty]
    public partial DateTime? FilterDate { get; set; } = DateTime.Now;

    partial void OnFilterDateChanged(DateTime? value)
    {
        if (!_populating)
        {
            _ = ReloadSuppliesAsync();
        }
    }

    [RelayCommand]
    private async Task OpenSupplierAsync(SupplierRow row)
    {
        _detailSupplierId = row.Id;
        IsDetailOpen = true;
        Supplies.Clear();
        OnPropertyChanged(nameof(SuppliesIsEmpty));

        SupplyReference = string.Empty;
        SupplyDescription = string.Empty;
        SupplyTotalAmount = 0;
        SupplyPaidAmount = 0;
        SupplyDate = DateTime.Now;
        ClearSupplyErrors();

        _populating = true;
        SelectedPeriod = SupplyPeriodOptions[0];
        FilterDate = DateTime.Now;
        _populating = false;

        await LoadDetailAsync();
    }

    private async Task LoadDetailAsync()
    {
        if (_detailSupplierId is not { } id)
        {
            return;
        }

        DetailIsLoading = true;
        DetailError = null;

        try
        {
            var profile = await _suppliers.ProfileAsync(id, Closing);

            if (profile is null)
            {
                ErrorMessage = "This supplier no longer exists.";
                CloseDetail();

                return;
            }

            DetailName = profile.Name;
            DetailStatusLine = profile.StatusLine;
            DetailPhoneDisplay = profile.PhoneDisplay;
            DetailEmailDisplay = profile.EmailDisplay;
            DetailAddressDisplay = profile.AddressDisplay;
            DetailCompaniesDisplay = profile.CompaniesDisplay;

            await ReloadSuppliesAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not load this supplier. {ex.Message}";
        }
        finally
        {
            DetailIsLoading = false;
        }
    }

    private async Task ReloadSuppliesAsync()
    {
        if (_detailSupplierId is not { } id)
        {
            return;
        }

        DetailIsLoading = true;
        DetailError = null;

        try
        {
            var reference = DateOnly.FromDateTime(FilterDate ?? DateTime.Now);
            var (supplies, totals) = await _suppliers.SuppliesAsync(id, SelectedPeriod.Value, reference, Closing);

            DetailTotalDisplay = Rs(totals.Total);
            DetailPaidDisplay = Rs(totals.Paid);
            DetailRemainingDisplay = Rs(totals.Remaining);

            Supplies.Clear();

            foreach (var supply in supplies)
            {
                Supplies.Add(supply);
            }

            OnPropertyChanged(nameof(SuppliesIsEmpty));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not load supply records. {ex.Message}";
        }
        finally
        {
            DetailIsLoading = false;
        }
    }

    [RelayCommand]
    private void CloseDetail()
    {
        IsDetailOpen = false;
        _detailSupplierId = null;
        Supplies.Clear();
        _ = LoadAsync();
    }

    // ── add supply record ───────────────────────────────────────

    [ObservableProperty]
    public partial string SupplyReference { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string SupplyDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial decimal SupplyTotalAmount { get; set; }

    [ObservableProperty]
    public partial decimal SupplyPaidAmount { get; set; }

    [ObservableProperty]
    public partial DateTime? SupplyDate { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial string? SupplyTotalError { get; set; }

    public bool HasSupplyTotalError => SupplyTotalError is not null;

    partial void OnSupplyTotalErrorChanged(string? value) => OnPropertyChanged(nameof(HasSupplyTotalError));

    [ObservableProperty]
    public partial string? SupplyPaidError { get; set; }

    public bool HasSupplyPaidError => SupplyPaidError is not null;

    partial void OnSupplyPaidErrorChanged(string? value) => OnPropertyChanged(nameof(HasSupplyPaidError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddSupplyCommand))]
    public partial bool IsAddingSupply { get; set; }

    private bool CanAddSupply => CanUpdate && !IsAddingSupply;

    [RelayCommand(CanExecute = nameof(CanAddSupply))]
    private async Task AddSupplyAsync()
    {
        if (_detailSupplierId is not { } id)
        {
            return;
        }

        IsAddingSupply = true;
        ClearSupplyErrors();

        try
        {
            var input = new SupplyInput
            {
                Reference = Blank(SupplyReference),
                Description = Blank(SupplyDescription),
                TotalAmount = SupplyTotalAmount,
                PaidAmount = SupplyPaidAmount,
                SuppliedAt = SupplyDate is { } d ? DateOnly.FromDateTime(d) : null,
            };

            var result = await _suppliers.AddSupplyAsync(id, input, Closing);

            if (!result.Succeeded)
            {
                SupplyTotalError = result["total_amount"];
                SupplyPaidError = result["paid_amount"];

                return;
            }

            StatusMessage = "Supply record added.";
            SupplyReference = string.Empty;
            SupplyDescription = string.Empty;
            SupplyTotalAmount = 0;
            SupplyPaidAmount = 0;
            SupplyDate = DateTime.Now;

            await ReloadSuppliesAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not add the supply record. {ex.Message}";
        }
        finally
        {
            IsAddingSupply = false;
        }
    }

    private void ClearSupplyErrors()
    {
        SupplyTotalError = null;
        SupplyPaidError = null;
    }

    // ── delete supply confirmation ───────────────────────────────

    private SupplierSupplyRow? _deleteSupplyTarget;

    [ObservableProperty]
    public partial bool IsDeleteSupplyOpen { get; set; }

    [ObservableProperty]
    public partial string DeleteSupplyPrompt { get; set; } = string.Empty;

    [RelayCommand]
    private void ConfirmDeleteSupply(SupplierSupplyRow item)
    {
        if (!CanUpdate)
        {
            return;
        }

        _deleteSupplyTarget = item;
        DeleteSupplyPrompt = $"Delete this supply record ({item.ReferenceDisplay})?";
        IsDeleteSupplyOpen = true;
    }

    [RelayCommand]
    private void CancelDeleteSupply()
    {
        _deleteSupplyTarget = null;
        IsDeleteSupplyOpen = false;
    }

    [RelayCommand]
    private async Task DeleteSupplyAsync()
    {
        if (_deleteSupplyTarget is not { } target)
        {
            return;
        }

        IsDeleteSupplyOpen = false;

        try
        {
            await _suppliers.DeleteSupplyAsync(target.Id, Closing);
            StatusMessage = "Supply record removed.";
            await ReloadSuppliesAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not delete this record. {ex.Message}";
        }
        finally
        {
            _deleteSupplyTarget = null;
        }
    }

    /// <summary>Opens a remote receipt URL in the system browser — the only kind reachable from this client.</summary>
    [RelayCommand]
    private void OpenReceipt(SupplierSupplyRow item)
    {
        if (item.ReceiptUrl is not { } url)
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            DetailError = $"Could not open the receipt. {ex.Message}";
        }
    }

    // ── pay against a supply ─────────────────────────────────────

    private SupplierSupplyRow? _payTarget;

    [ObservableProperty]
    public partial bool IsPayOpen { get; set; }

    [ObservableProperty]
    public partial string PayReference { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string PayTotalsSummary { get; set; } = string.Empty;

    public ObservableCollection<SupplierPaymentRow> PayHistory { get; } = [];

    public bool PayHistoryIsEmpty => PayHistory.Count == 0;

    [ObservableProperty]
    public partial decimal PayAmount { get; set; }

    [ObservableProperty]
    public partial DateTime? PayDate { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial string PayNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? PayAmountError { get; set; }

    public bool HasPayAmountError => PayAmountError is not null;

    partial void OnPayAmountErrorChanged(string? value) => OnPropertyChanged(nameof(HasPayAmountError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecordSupplyPaymentCommand))]
    public partial bool IsRecordingSupplyPayment { get; set; }

    [RelayCommand]
    private void OpenPay(SupplierSupplyRow item)
    {
        if (!CanUpdate || item.RemainingAmount <= 0)
        {
            return;
        }

        _payTarget = item;
        PayReference = item.ReferenceDisplay;
        PayTotalsSummary = $"Total {Rs(item.TotalAmount)} · Paid {Rs(item.PaidAmount)} · Remaining {Rs(item.RemainingAmount)}";

        PayHistory.Clear();

        foreach (var payment in item.Payments)
        {
            PayHistory.Add(payment);
        }

        OnPropertyChanged(nameof(PayHistoryIsEmpty));

        PayAmount = item.RemainingAmount;
        PayDate = DateTime.Now;
        PayNote = string.Empty;
        PayAmountError = null;
        IsPayOpen = true;
    }

    [RelayCommand]
    private void ClosePay() => IsPayOpen = false;

    private bool CanRecordSupplyPayment => !IsRecordingSupplyPayment;

    [RelayCommand(CanExecute = nameof(CanRecordSupplyPayment))]
    private async Task RecordSupplyPaymentAsync()
    {
        if (_payTarget is not { } target)
        {
            return;
        }

        IsRecordingSupplyPayment = true;
        PayAmountError = null;

        try
        {
            var result = await _suppliers.RecordSupplyPaymentAsync(
                target.Id,
                PayAmount,
                PayDate is { } d ? DateOnly.FromDateTime(d) : null,
                Blank(PayNote),
                Closing);

            if (!result.Succeeded)
            {
                PayAmountError = result["amount"] ?? result["note"];

                return;
            }

            StatusMessage = "Payment recorded.";
            IsPayOpen = false;

            await ReloadSuppliesAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            PayAmountError = ex.Message;
        }
        finally
        {
            IsRecordingSupplyPayment = false;
        }
    }
}
