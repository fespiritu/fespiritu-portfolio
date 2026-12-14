// TRAINING SAMPLE: deliberately vulnerable. Not compiled into the app. See README.md.
// The key below is random text in a generic format. It is not a credential for any service.
using System.Net.Http.Headers;

namespace Samples.Vulnerable;

public sealed class PaymentClient(HttpClient http)
{
    // TRUE POSITIVE (CWE-798): a secret committed to source control. Anyone with the repo has it,
    // and it stays in git history after deletion. Fix: rotate, then load from Key Vault.
    private const string payment_api_key = "q7Rt2Lx9Vb4Nm8Kc1Zp6Wd3Hs5Jf0Gy2";

    public async Task<string> ChargeAsync(decimal amount)
    {
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", payment_api_key);
        var response = await http.PostAsync("https://payments.example.test/charge", new StringContent(amount.ToString()));
        return await response.Content.ReadAsStringAsync();
    }
}
