using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Pharmacy.Core;
using Pharmacy.Core.Enums;
using Pharmacy.Core.Loans;
using Pharmacy.Desktop.Services;

namespace Pharmacy.Desktop.ViewModels;

/// <summary>
/// One borrower on the listing screen, wrapped so the view binds display
/// strings and status flags rather than re-deriving them in XAML. Mirrors
/// the columns <c>LoanController::index()</c> maps for DataTables.
/// </summary>
public sealed class BorrowerListItem(BorrowerRow row)
{
    public BorrowerRow Row { get; } = row;

    public ulong Id => Row.Id;

    public string Name => Row.Name;

    public string PhoneDisplay => Row.Phone ?? "—";

    public int LoanCount => Row.LoanCount;

    public string LentText => "Rs " + Row.Lent.ToString("N2", CultureInfo.InvariantCulture);

    public string RepaidText => "Rs " + Row.Repaid.ToString("N2", CultureInfo.InvariantCulture);

    public string OutstandingText => "Rs " + Row.Outstanding.ToString("N2", CultureInfo.InvariantCulture);

    public bool IsOwed => Row.Outstanding > 0;

    public string LastBorrowedText => Row.LastBorrowedOn?.ToString("dd MMM yyyy") ?? "—";

    public string StatusLabel => IsOwed ? "Owes" : "Settled";
}

/// <summary>
/// One loan on the borrower detail screen, plus the inline pay-an-instalment
/// form the web renders as a small form per row.
/// </summary>
public sealed partial class LoanCardRow : ObservableObject
{
    public LoanCardRow(LoanRow row)
    {
        Row = row;
        PayAmount = row.Remaining;
    }

    public LoanRow Row { get; }

    public ulong Id => Row.Id;

    public string AmountText => Rs(Row.Amount);

    public string PaidText => Rs(Row.Paid);

    public string RemainingText => Rs(Row.Remaining);

    public string BorrowedOnText => Row.BorrowedOn.ToString("dd MMM yyyy");

    public string DueOnText => Row.DueOn?.ToString("dd MMM yyyy") ?? "—";

    public string NoteText => Row.Note ?? "—";

    public string StatusLabel => Row.Status.Label();

    public bool IsUnpaid => Row.Status == LoanStatus.Unpaid;

    public bool IsPartial => Row.Status == LoanStatus.Partial;

    public bool IsPaid => Row.Status == LoanStatus.Paid;

    public bool IsOverdue => Row.Status == LoanStatus.Overdue;

    public bool CanPay => Row.Remaining > 0;

    public bool CanDeleteRow => Row.Paid == 0;

    [ObservableProperty]
    public partial decimal PayAmount { get; set; }

    [ObservableProperty]
    public partial string PayNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsPaying { get; set; }

    [ObservableProperty]
    public partial string? PayError { get; set; }

    public bool HasPayError => PayError is not null;

    partial void OnPayErrorChanged(string? value) => OnPropertyChanged(nameof(HasPayError));

    private static string Rs(decimal value) => "Rs " + value.ToString("N2", CultureInfo.InvariantCulture);
}

/// <summary>
/// Borrowers and their loan ledgers. Port of <c>dashboard/loans/index.blade.php</c>
/// (list + "Lend money" modal) and <c>show.blade.php</c> (detail panel),
/// swapping list/detail the way <see cref="SuppliersViewModel"/> does.
/// </summary>
public sealed partial class LoansViewModel : ListingViewModel<BorrowerListItem>
{
    private readonly LoanService _loans;
    private readonly ulong _staffUserId;

    public LoansViewModel(LoanService loans, UserSession session)
    {
        _loans = loans;

        var user = session.Current;
        _staffUserId = user.Id;

        CanCreate = user.Can("loans.create");
        CanManage = user.Can("loans.manage");
        CanDelete = user.Can("loans.delete");

        SortColumn = "name";

        _ = LoadTotalsAsync();
        _ = LoadAsync();
    }

    public bool CanCreate { get; }

    public bool CanManage { get; }

    public bool CanDelete { get; }

    protected override string LoadErrorPrefix => "Could not load borrowers.";

    public string NameSortGlyph => SortGlyph("name");

    public string PhoneSortGlyph => SortGlyph("phone");

    public string LoansSortGlyph => SortGlyph("loans");

    public string LentSortGlyph => SortGlyph("lent");

    public string RepaidSortGlyph => SortGlyph("repaid");

    public string OutstandingSortGlyph => SortGlyph("outstanding");

    public string LastSortGlyph => SortGlyph("last");

    // ── totals cards ─────────────────────────────────────────

    [ObservableProperty]
    public partial string OutstandingValue { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial bool OutstandingOwed { get; set; }

    [ObservableProperty]
    public partial string OpenLoansValue { get; set; } = "0";

    [ObservableProperty]
    public partial string OverdueValue { get; set; } = "0";

    [ObservableProperty]
    public partial bool HasOverdue { get; set; }

    private async Task LoadTotalsAsync()
    {
        try
        {
            var totals = await _loans.TotalsAsync(Closing);

            OutstandingValue = Rs(totals.Outstanding);
            OutstandingOwed = totals.Outstanding > 0;
            OpenLoansValue = totals.OpenLoans.ToString(CultureInfo.InvariantCulture);
            OverdueValue = totals.Overdue.ToString(CultureInfo.InvariantCulture);
            HasOverdue = totals.Overdue > 0;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not load loan totals. {ex.Message}";
        }
    }

    private static string Rs(decimal value) => "Rs " + value.ToString("N2", CultureInfo.InvariantCulture);

    private static string? Blank(string value) => string.IsNullOrWhiteSpace(value) ? null : value;

    // ── listing hooks ─────────────────────────────────────────

    protected override async Task<IReadOnlyList<BorrowerListItem>> FetchAsync(CancellationToken cancellationToken)
    {
        var rows = await _loans.ListAsync(cancellationToken);

        return rows.Select(r => new BorrowerListItem(r)).ToList();
    }

    protected override bool Matches(BorrowerListItem item, string needle) =>
        item.Name.Contains(needle, StringComparison.OrdinalIgnoreCase)
        || item.PhoneDisplay.Contains(needle, StringComparison.OrdinalIgnoreCase);

    protected override IEnumerable<BorrowerListItem> Sort(
        IEnumerable<BorrowerListItem> items,
        string column,
        bool descending) => column switch
        {
            "phone" => descending
                ? items.OrderByDescending(i => i.PhoneDisplay, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.PhoneDisplay, StringComparer.OrdinalIgnoreCase),
            "loans" => descending ? items.OrderByDescending(i => i.LoanCount) : items.OrderBy(i => i.LoanCount),
            "lent" => descending ? items.OrderByDescending(i => i.Row.Lent) : items.OrderBy(i => i.Row.Lent),
            "repaid" => descending ? items.OrderByDescending(i => i.Row.Repaid) : items.OrderBy(i => i.Row.Repaid),
            "outstanding" => descending ? items.OrderByDescending(i => i.Row.Outstanding) : items.OrderBy(i => i.Row.Outstanding),
            "last" => descending ? items.OrderByDescending(i => i.Row.LastBorrowedOn) : items.OrderBy(i => i.Row.LastBorrowedOn),
            _ => descending
                ? items.OrderByDescending(i => i.Name, StringComparer.OrdinalIgnoreCase)
                : items.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase),
        };

    protected override void OnSortChanged()
    {
        OnPropertyChanged(nameof(NameSortGlyph));
        OnPropertyChanged(nameof(PhoneSortGlyph));
        OnPropertyChanged(nameof(LoansSortGlyph));
        OnPropertyChanged(nameof(LentSortGlyph));
        OnPropertyChanged(nameof(RepaidSortGlyph));
        OnPropertyChanged(nameof(OutstandingSortGlyph));
        OnPropertyChanged(nameof(LastSortGlyph));
    }

    // ── "Lend money" editor ─────────────────────────────────────

    [ObservableProperty]
    public partial bool IsEditorOpen { get; set; }

    [ObservableProperty]
    public partial string EditorName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EditorPhone { get; set; } = string.Empty;

    [ObservableProperty]
    public partial decimal EditorAmount { get; set; }

    [ObservableProperty]
    public partial DateTime? EditorBorrowedOn { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial DateTime? EditorDueOn { get; set; }

    [ObservableProperty]
    public partial string EditorNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? EditorNameError { get; set; }

    public bool HasEditorNameError => EditorNameError is not null;

    partial void OnEditorNameErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorNameError));

    [ObservableProperty]
    public partial string? EditorAmountError { get; set; }

    public bool HasEditorAmountError => EditorAmountError is not null;

    partial void OnEditorAmountErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorAmountError));

    [ObservableProperty]
    public partial string? EditorDueOnError { get; set; }

    public bool HasEditorDueOnError => EditorDueOnError is not null;

    partial void OnEditorDueOnErrorChanged(string? value) => OnPropertyChanged(nameof(HasEditorDueOnError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveLoanCommand))]
    public partial bool IsSaving { get; set; }

    [RelayCommand]
    private void NewLoan()
    {
        if (!CanCreate)
        {
            return;
        }

        EditorName = string.Empty;
        EditorPhone = string.Empty;
        EditorAmount = 0;
        EditorBorrowedOn = DateTime.Now;
        EditorDueOn = null;
        EditorNote = string.Empty;
        ClearEditorErrors();
        IsEditorOpen = true;
    }

    [RelayCommand]
    private void CloseEditor() => IsEditorOpen = false;

    private void ClearEditorErrors()
    {
        EditorNameError = null;
        EditorAmountError = null;
        EditorDueOnError = null;
    }

    private bool CanSaveLoan => !IsSaving;

    [RelayCommand(CanExecute = nameof(CanSaveLoan))]
    private async Task SaveLoanAsync()
    {
        IsSaving = true;
        ClearEditorErrors();

        try
        {
            var input = new LendMoneyInput(
                EditorName,
                Blank(EditorPhone),
                EditorAmount,
                DateOnly.FromDateTime(EditorBorrowedOn ?? DateTime.Now),
                EditorDueOn is { } d ? DateOnly.FromDateTime(d) : null,
                Blank(EditorNote));

            var result = await _loans.LendAsync(input, _staffUserId, Closing);

            if (!result.Succeeded)
            {
                EditorNameError = result["name"] ?? result["phone"];
                EditorAmountError = result["amount"];
                EditorDueOnError = result["due_on"] ?? result["note"];

                return;
            }

            StatusMessage = $"Loan of {Rs(EditorAmount)} recorded.";
            IsEditorOpen = false;

            await LoadAsync();
            await LoadTotalsAsync();

            if (result.BorrowerId is { } borrowerId)
            {
                var row = All.FirstOrDefault(b => b.Id == borrowerId);

                if (row is not null)
                {
                    await OpenBorrowerAsync(row);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Could not record the loan. {ex.Message}";
        }
        finally
        {
            IsSaving = false;
        }
    }

    // ── detail ───────────────────────────────────────────────────

    private ulong? _detailBorrowerId;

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
    public partial string DetailPhone { get; set; } = "No phone on file";

    [ObservableProperty]
    public partial string DetailLoansCount { get; set; } = "0";

    [ObservableProperty]
    public partial string DetailLent { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string DetailRepaid { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial string DetailOutstanding { get; set; } = "Rs 0.00";

    [ObservableProperty]
    public partial bool DetailOwed { get; set; }

    [ObservableProperty]
    public partial string DetailOpenLoans { get; set; } = "0";

    [ObservableProperty]
    public partial bool DetailCanDeleteBorrower { get; set; }

    public ObservableCollection<LoanCardRow> DetailLoans { get; } = [];

    public bool DetailLoansIsEmpty => DetailLoans.Count == 0;

    public ObservableCollection<MonthlyLoanDisplay> DetailMonthly { get; } = [];

    public bool DetailMonthlyIsEmpty => DetailMonthly.Count == 0;

    public ObservableCollection<PaymentDisplay> DetailPayments { get; } = [];

    public bool DetailPaymentsIsEmpty => DetailPayments.Count == 0;

    [RelayCommand]
    private async Task OpenBorrowerAsync(BorrowerListItem row)
    {
        _detailBorrowerId = row.Id;
        IsDetailOpen = true;

        LendMoreAmount = 0;
        LendMoreBorrowedOn = DateTime.Now;
        LendMoreDueOn = null;
        LendMoreNote = string.Empty;
        ClearLendMoreErrors();

        await LoadDetailAsync();
    }

    private async Task LoadDetailAsync()
    {
        if (_detailBorrowerId is not { } id)
        {
            return;
        }

        DetailIsLoading = true;
        DetailError = null;

        try
        {
            var detail = await _loans.DetailAsync(id, Closing);

            if (detail is null)
            {
                ErrorMessage = "This borrower no longer exists.";
                CloseDetail();

                return;
            }

            DetailName = detail.Name;
            DetailPhone = detail.Phone ?? "No phone on file";

            DetailLoansCount = detail.Summary.Loans.ToString(CultureInfo.InvariantCulture);
            DetailLent = Rs(detail.Summary.Lent);
            DetailRepaid = Rs(detail.Summary.Repaid);
            DetailOutstanding = Rs(detail.Summary.Outstanding);
            DetailOwed = detail.Summary.Outstanding > 0;
            DetailOpenLoans = detail.Summary.OpenLoans.ToString(CultureInfo.InvariantCulture);
            DetailCanDeleteBorrower = CanDelete && detail.Summary.Loans == 0;

            DetailLoans.Clear();
            foreach (var loan in detail.Loans)
            {
                DetailLoans.Add(new LoanCardRow(loan));
            }

            OnPropertyChanged(nameof(DetailLoansIsEmpty));

            DetailMonthly.Clear();
            foreach (var month in detail.Monthly)
            {
                DetailMonthly.Add(new MonthlyLoanDisplay(
                    new DateOnly(month.Year, month.Month, 1).ToString("MMM yyyy"),
                    Rs(month.Lent),
                    Rs(month.Repaid)));
            }

            OnPropertyChanged(nameof(DetailMonthlyIsEmpty));

            DetailPayments.Clear();
            foreach (var payment in detail.Payments)
            {
                DetailPayments.Add(new PaymentDisplay(
                    payment.PaidAt.ToString("dd MMM yyyy, hh:mm tt"),
                    Rs(payment.Amount),
                    payment.Note ?? "—",
                    payment.ReceivedBy ?? "—"));
            }

            OnPropertyChanged(nameof(DetailPaymentsIsEmpty));
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not load this borrower. {ex.Message}";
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
        _detailBorrowerId = null;
        DetailLoans.Clear();
        DetailMonthly.Clear();
        DetailPayments.Clear();

        _ = LoadAsync();
        _ = LoadTotalsAsync();
    }

    // ── "Lend more" (another loan for this borrower) ────────────

    [ObservableProperty]
    public partial decimal LendMoreAmount { get; set; }

    [ObservableProperty]
    public partial DateTime? LendMoreBorrowedOn { get; set; } = DateTime.Now;

    [ObservableProperty]
    public partial DateTime? LendMoreDueOn { get; set; }

    [ObservableProperty]
    public partial string LendMoreNote { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string? LendMoreAmountError { get; set; }

    public bool HasLendMoreAmountError => LendMoreAmountError is not null;

    partial void OnLendMoreAmountErrorChanged(string? value) => OnPropertyChanged(nameof(HasLendMoreAmountError));

    [ObservableProperty]
    public partial string? LendMoreDueOnError { get; set; }

    public bool HasLendMoreDueOnError => LendMoreDueOnError is not null;

    partial void OnLendMoreDueOnErrorChanged(string? value) => OnPropertyChanged(nameof(HasLendMoreDueOnError));

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LendMoreCommand))]
    public partial bool IsLendingMore { get; set; }

    private void ClearLendMoreErrors()
    {
        LendMoreAmountError = null;
        LendMoreDueOnError = null;
    }

    private bool CanLendMore => CanCreate && !IsLendingMore;

    [RelayCommand(CanExecute = nameof(CanLendMore))]
    private async Task LendMoreAsync()
    {
        if (_detailBorrowerId is not { } id)
        {
            return;
        }

        IsLendingMore = true;
        ClearLendMoreErrors();

        try
        {
            var input = new AddLoanInput(
                LendMoreAmount,
                DateOnly.FromDateTime(LendMoreBorrowedOn ?? DateTime.Now),
                LendMoreDueOn is { } d ? DateOnly.FromDateTime(d) : null,
                Blank(LendMoreNote));

            var result = await _loans.AddLoanAsync(id, input, _staffUserId, Closing);

            if (!result.Succeeded)
            {
                LendMoreAmountError = result["amount"];
                LendMoreDueOnError = result["due_on"] ?? result["note"];

                return;
            }

            StatusMessage = $"Loan of {Rs(LendMoreAmount)} recorded.";
            LendMoreAmount = 0;
            LendMoreBorrowedOn = DateTime.Now;
            LendMoreDueOn = null;
            LendMoreNote = string.Empty;

            await LoadDetailAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not record the loan. {ex.Message}";
        }
        finally
        {
            IsLendingMore = false;
        }
    }

    // ── pay an instalment on a loan ──────────────────────────────

    [RelayCommand]
    private async Task PayInstalmentAsync(LoanCardRow row)
    {
        if (!CanManage || row.IsPaying)
        {
            return;
        }

        row.IsPaying = true;
        row.PayError = null;

        try
        {
            var result = await _loans.RecordPaymentAsync(row.Id, row.PayAmount, Blank(row.PayNote), _staffUserId, Closing);

            if (!result.Succeeded)
            {
                row.PayError = result.Message;

                return;
            }

            StatusMessage = $"Payment of {Rs(row.PayAmount)} recorded.";
            await LoadDetailAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            row.PayError = ex.Message;
        }
        finally
        {
            row.IsPaying = false;
        }
    }

    [RelayCommand]
    private async Task SettleAsync(LoanCardRow row)
    {
        if (!CanManage || row.IsPaying)
        {
            return;
        }

        row.IsPaying = true;
        row.PayError = null;

        try
        {
            var settled = await _loans.SettleAsync(row.Id, _staffUserId, Closing);

            StatusMessage = settled is { } amount
                ? $"Loan settled in full — {Rs(amount)} recorded."
                : "That loan was already fully paid.";

            await LoadDetailAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            row.PayError = ex.Message;
        }
        finally
        {
            row.IsPaying = false;
        }
    }

    // ── delete a loan ─────────────────────────────────────────────

    private LoanCardRow? _deleteLoanTarget;

    [ObservableProperty]
    public partial bool IsDeleteLoanOpen { get; set; }

    [RelayCommand]
    private void ConfirmDeleteLoan(LoanCardRow row)
    {
        if (!CanDelete)
        {
            return;
        }

        _deleteLoanTarget = row;
        IsDeleteLoanOpen = true;
    }

    [RelayCommand]
    private void CancelDeleteLoan()
    {
        _deleteLoanTarget = null;
        IsDeleteLoanOpen = false;
    }

    [RelayCommand]
    private async Task DeleteLoanAsync()
    {
        if (_deleteLoanTarget is not { } target)
        {
            return;
        }

        IsDeleteLoanOpen = false;

        try
        {
            var result = await _loans.DeleteLoanAsync(target.Id, Closing);

            if (!result.Succeeded)
            {
                DetailError = result.Message;

                return;
            }

            StatusMessage = "Loan deleted.";
            await LoadDetailAsync();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not delete the loan. {ex.Message}";
        }
        finally
        {
            _deleteLoanTarget = null;
        }
    }

    // ── delete the borrower ─────────────────────────────────────

    [ObservableProperty]
    public partial bool IsDeleteBorrowerOpen { get; set; }

    [RelayCommand]
    private void ConfirmDeleteBorrower()
    {
        if (!DetailCanDeleteBorrower)
        {
            return;
        }

        IsDeleteBorrowerOpen = true;
    }

    [RelayCommand]
    private void CancelDeleteBorrower() => IsDeleteBorrowerOpen = false;

    [RelayCommand]
    private async Task DeleteBorrowerAsync()
    {
        if (_detailBorrowerId is not { } id)
        {
            return;
        }

        IsDeleteBorrowerOpen = false;
        var name = DetailName;

        try
        {
            var result = await _loans.DeleteBorrowerAsync(id, name, Closing);

            if (!result.Succeeded)
            {
                DetailError = result.Message;

                return;
            }

            StatusMessage = $"Deleted {name}.";
            CloseDetail();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DetailError = $"Could not delete {name}. {ex.Message}";
        }
    }
}

public sealed record MonthlyLoanDisplay(string Month, string LentText, string RepaidText);

public sealed record PaymentDisplay(string When, string AmountText, string Note, string ReceivedBy);
