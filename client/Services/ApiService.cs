using System;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace DefectDetectionClient.Services
{
    public class ApiService
    {
        private readonly HttpClient _httpClient;
        private readonly string _baseUrl;

        public ApiService(string baseUrl = "http://localhost:5000")
        {
            _baseUrl = baseUrl;
            _httpClient = new HttpClient();
            _httpClient.DefaultRequestHeaders.Accept.Add(
                new MediaTypeWithQualityHeaderValue("application/json"));
        }

        public async Task<bool> MarkFalsePositiveAsync(int defectId, bool isFalsePositive = true)
        {
            try
            {
                var requestData = new { value = isFalsePositive };
                var json = JsonConvert.SerializeObject(requestData);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                var response = await _httpClient.PutAsync(
                    $"{_baseUrl}/api/defects/{defectId}/false-positive",
                    content);

                response.EnsureSuccessStatusCode();

                var responseContent = await response.Content.ReadAsStringAsync();
                var result = JsonConvert.DeserializeObject<FalsePositiveResponse>(responseContent);

                return result?.success ?? false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"标记误报失败: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> StartRetrainAsync()
        {
            try
            {
                var response = await _httpClient.PostAsync(
                    $"{_baseUrl}/api/retrain/start",
                    null);

                response.EnsureSuccessStatusCode();

                var responseContent = await response.Content.ReadAsStringAsync();
                var result = JsonConvert.DeserializeObject<RetrainResponse>(responseContent);

                return result?.success ?? false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"启动重训练失败: {ex.Message}");
                return false;
            }
        }

        public async Task<bool> GetRetrainStatusAsync()
        {
            try
            {
                var response = await _httpClient.GetAsync($"{_baseUrl}/api/retrain/status");
                response.EnsureSuccessStatusCode();

                var responseContent = await response.Content.ReadAsStringAsync();
                var result = JsonConvert.DeserializeObject<RetrainStatusResponse>(responseContent);

                return result?.is_retraining ?? false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"获取重训练状态失败: {ex.Message}");
                return false;
            }
        }

        public void Dispose()
        {
            _httpClient?.Dispose();
        }

        private class FalsePositiveResponse
        {
            public bool success { get; set; }
            public int id { get; set; }
            public bool is_false_positive { get; set; }
        }

        private class RetrainResponse
        {
            public bool success { get; set; }
            public string message { get; set; } = string.Empty;
        }

        private class RetrainStatusResponse
        {
            public bool is_retraining { get; set; }
        }
    }
}
