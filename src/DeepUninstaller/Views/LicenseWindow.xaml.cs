using System.Windows;
using DeepUninstaller.Security;

namespace DeepUninstaller.Views;

public partial class LicenseWindow : Window
{
    public LicenseWindow()
    {
        InitializeComponent();
        RefreshUi();
    }

    private void RefreshUi()
    {
        string hwid = LicenseVerifier.GetMachineHardwareId();
        TxtMachineHwid.Text = $"Machine HWID: {hwid}";

        var lic = LicenseVerifier.GetCurrentLicenseStatus();
        if (lic.IsActivated)
        {
            TxtLicStatus.Text = $"Status: Active ({lic.Tier})";
            TxtLicDetails.Text = $"Owner: {lic.Owner}  •  Expires: {lic.ExpiresUtc:yyyy-MM-dd}";
        }
        else
        {
            TxtLicStatus.Text = "Status: Community / Unlicensed";
            TxtLicDetails.Text = "Enter a Pro license key to unlock full commercial features.";
        }
    }

    private void BtnCopyHwid_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Clipboard.SetText(LicenseVerifier.GetMachineHardwareId());
            MessageBox.Show("Machine HWID copied to clipboard.", "License", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not access clipboard: {ex.Message}", "License", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async void BtnActivateOnline_Click(object sender, RoutedEventArgs e)
    {
        BtnActivateOnline.IsEnabled = false;
        var (ok, msg, _) = await LicenseVerifier.ActivateOnlineAsync(TxtLicenseKey.Text);
        RefreshUi();
        MessageBox.Show(msg, "Online Activation", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        BtnActivateOnline.IsEnabled = true;
    }

    private void BtnApplyOffline_Click(object sender, RoutedEventArgs e)
    {
        string token = TxtOfflineToken.Text.Trim();
        if (LicenseVerifier.VerifySignedLicense(token, out var payload) && payload is not null)
        {
            LicenseVerifier.SaveProtectedLicense(token);
            RefreshUi();
            MessageBox.Show($"Offline license verified for {payload.Owner} ({payload.Tier}).", "Offline Activation", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        else
        {
            MessageBox.Show("Invalid, expired, or HWID-mismatched offline token.", "Verification Failed", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnDeactivate_Click(object sender, RoutedEventArgs e)
    {
        LicenseVerifier.ClearLocalLicense();
        RefreshUi();
        MessageBox.Show("Local license removed from this machine.", "Deactivated", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
