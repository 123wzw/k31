using System;
using System.Windows;
using System.Windows.Media.Imaging;
using DefectDetectionClient.Models;
using DefectDetectionClient.Services;

namespace DefectDetectionClient.Windows
{
    public partial class AlertPopupWindow : Window
    {
        private readonly ImageCacheService _imageCacheService;
        private readonly ApiService? _apiService;
        private readonly DefectMessage _defectMessage;

        public AlertPopupWindow(DefectMessage defectMessage, ImageCacheService? imageCacheService = null, ApiService? apiService = null)
        {
            InitializeComponent();
            _defectMessage = defectMessage;
            _imageCacheService = imageCacheService ?? new ImageCacheService();
            _apiService = apiService;
            
            DisplayDefectInfo(defectMessage);
            UpdateFalsePositiveButton();
            LoadImageAsync(defectMessage.image_path);
        }

        private void DisplayDefectInfo(DefectMessage defectMessage)
        {
            ClassNameText.Text = defectMessage.class_name;
            ConfidenceText.Text = defectMessage.ConfidenceDisplay;
            TimestampText.Text = defectMessage.ParsedTimestamp.ToString("yyyy-MM-dd HH:mm:ss");
            DeviceIdText.Text = defectMessage.device_id;
        }

        private void UpdateFalsePositiveButton()
        {
            if (_defectMessage.is_false_positive)
            {
                FalsePositiveButton.Content = "取消误报";
                FalsePositiveButton.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0x95, 0xA5, 0xA6));
            }
            else
            {
                FalsePositiveButton.Content = "标记误报";
                FalsePositiveButton.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(0xF3, 0x9C, 0x12));
            }
        }

        private async void LoadImageAsync(string imagePath)
        {
            try
            {
                LoadingText.Visibility = Visibility.Visible;
                DefectImage.Visibility = Visibility.Collapsed;
                NoImageText.Visibility = Visibility.Collapsed;

                var bitmap = await _imageCacheService.GetImageAsync(imagePath);

                if (bitmap != null)
                {
                    DefectImage.Source = bitmap;
                    DefectImage.Visibility = Visibility.Visible;
                    LoadingText.Visibility = Visibility.Collapsed;
                }
                else
                {
                    NoImageText.Visibility = Visibility.Visible;
                    LoadingText.Visibility = Visibility.Collapsed;
                }
            }
            catch
            {
                NoImageText.Visibility = Visibility.Visible;
                LoadingText.Visibility = Visibility.Collapsed;
            }
        }

        private async void FalsePositiveButton_Click(object sender, RoutedEventArgs e)
        {
            if (_apiService == null)
            {
                MessageBox.Show("API服务未初始化", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            FalsePositiveButton.IsEnabled = false;
            var originalContent = FalsePositiveButton.Content;
            FalsePositiveButton.Content = "提交中...";

            try
            {
                var newValue = !_defectMessage.is_false_positive;
                var success = await _apiService.MarkFalsePositiveAsync(_defectMessage.id, newValue);

                if (success)
                {
                    _defectMessage.is_false_positive = newValue;
                    UpdateFalsePositiveButton();
                    MessageBox.Show(
                        newValue ? "已标记为误报" : "已取消误报标记",
                        "成功",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);
                }
                else
                {
                    MessageBox.Show("标记失败，请检查服务器连接", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"标记失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                FalsePositiveButton.IsEnabled = true;
            }
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
