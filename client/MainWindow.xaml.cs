using System;
using System.Collections.ObjectModel;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using MQTTnet;
using MQTTnet.Client;
using MQTTnet.Protocol;
using Newtonsoft.Json;
using DefectDetectionClient.Models;
using DefectDetectionClient.Services;
using DefectDetectionClient.Windows;

namespace DefectDetectionClient
{
    public partial class MainWindow : Window
    {
        private IMqttClient? _mqttClient;
        private readonly ObservableCollection<DefectMessage> _defectMessages;
        private readonly object _defectMessagesLock;
        private int _todayCount;
        private int _nextId;
        private MessageQueueService<string>? _messageQueue;
        private ImageCacheService? _imageCacheService;
        private ApiService? _apiService;
        private CancellationTokenSource? _cancellationTokenSource;
        private bool _isRetraining;

        public MainWindow()
        {
            InitializeComponent();
            
            _defectMessages = new ObservableCollection<DefectMessage>();
            _defectMessagesLock = new object();
            _todayCount = 0;
            _nextId = 1;
            _isRetraining = false;
            
            BindingOperations.EnableCollectionSynchronization(_defectMessages, _defectMessagesLock);
            DefectListView.ItemsSource = _defectMessages;
            
            InitializeServices();
        }

        private void InitializeServices()
        {
            _imageCacheService = new ImageCacheService(
                maxCacheSize: 50,
                maxImageWidth: 800,
                maxImageHeight: 600
            );

            _apiService = new ApiService("http://localhost:5000");

            _cancellationTokenSource = new CancellationTokenSource();

            _messageQueue = new MessageQueueService<string>(
                processMessageFunc: ProcessMessageAsync,
                maxQueueSize: 100
            );
        }

        private async void ConnectButton_Click(object sender, RoutedEventArgs e)
        {
            if (_mqttClient == null || !_mqttClient.IsConnected)
            {
                await ConnectMqtt();
            }
            else
            {
                await DisconnectMqtt();
            }
        }

        private async Task ConnectMqtt()
        {
            try
            {
                var factory = new MqttFactory();
                _mqttClient = factory.CreateMqttClient();

                _mqttClient.ConnectedAsync += async e =>
                {
                    await Dispatcher.InvokeAsync(() =>
                    {
                        StatusText.Text = "已连接";
                        StatusText.Foreground = System.Windows.Media.Brushes.Green;
                        ConnectButton.Content = "断开连接";
                        ConnectButton.Background = System.Windows.Media.Brushes.IndianRed;
                    }, DispatcherPriority.Background);

                    await _mqttClient.SubscribeAsync(new MqttTopicFilterBuilder()
                        .WithTopic("defect_detection/alerts")
                        .WithQualityOfServiceLevel(MqttQualityOfServiceLevel.AtLeastOnce)
                        .Build());
                };

                _mqttClient.DisconnectedAsync += e =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        StatusText.Text = "未连接";
                        StatusText.Foreground = System.Windows.Media.Brushes.Red;
                        ConnectButton.Content = "连接 MQTT";
                        ConnectButton.Background = new System.Windows.Media.SolidColorBrush(ColorFromHex("#FF3498DB"));
                    }, DispatcherPriority.Background);
                    return Task.CompletedTask;
                };

                _mqttClient.ApplicationMessageReceivedAsync += e =>
                {
                    var payload = Encoding.UTF8.GetString(e.ApplicationMessage.Payload);
                    _messageQueue?.Enqueue(payload);
                    return Task.CompletedTask;
                };

                var options = new MqttClientOptionsBuilder()
                    .WithClientId("wpf_client_" + Guid.NewGuid().ToString("N"))
                    .WithTcpServer("localhost", 1883)
                    .WithCleanSession()
                    .Build();

                await _mqttClient.ConnectAsync(options);
            }
            catch (Exception ex)
            {
                MessageBox.Show($"连接失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async Task DisconnectMqtt()
        {
            if (_mqttClient != null)
            {
                await _mqttClient.DisconnectAsync();
            }
        }

        private async Task ProcessMessageAsync(string payload)
        {
            try
            {
                var defect = await Task.Run(() => 
                    JsonConvert.DeserializeObject<DefectMessage>(payload), 
                    _cancellationTokenSource?.Token ?? default
                );

                if (defect == null) return;

                _ = Task.Run(async () => 
                {
                    try
                    {
                        await _imageCacheService?.GetImageAsync(
                            defect.image_path, 
                            _cancellationTokenSource?.Token ?? default
                        )!;
                    }
                    catch
                    {
                    }
                }, _cancellationTokenSource?.Token ?? default);

                await Dispatcher.InvokeAsync(() =>
                {
                    UpdateUiWithDefect(defect);
                    ShowAlertPopup(defect);
                }, DispatcherPriority.Background);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                Console.WriteLine($"处理消息失败: {ex.Message}");
            }
        }

        private void UpdateUiWithDefect(DefectMessage defect)
        {
            defect.id = _nextId++;

            lock (_defectMessagesLock)
            {
                _defectMessages.Insert(0, defect);

                if (_defectMessages.Count > 100)
                {
                    _defectMessages.RemoveAt(_defectMessages.Count - 1);
                }
            }

            TotalCountText.Text = _defectMessages.Count.ToString();

            if (defect.ParsedTimestamp.Date == DateTime.Now.Date)
            {
                _todayCount++;
                TodayCountText.Text = _todayCount.ToString();
            }

            RecentClassText.Text = defect.class_name;
        }

        private void ShowAlertPopup(DefectMessage defect)
        {
            var popup = new AlertPopupWindow(defect, _imageCacheService, _apiService);
            popup.Show();
        }

        private async void FalsePositiveButton_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button button && button.CommandParameter is DefectMessage defect)
            {
                await MarkFalsePositiveAsync(defect);
            }
        }

        private async Task MarkFalsePositiveAsync(DefectMessage defect)
        {
            if (defect.IsReporting) return;

            defect.IsReporting = true;

            try
            {
                var newValue = !defect.is_false_positive;
                var success = await _apiService!.MarkFalsePositiveAsync(defect.id, newValue);

                if (success)
                {
                    defect.is_false_positive = newValue;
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
                defect.IsReporting = false;
            }
        }

        private async void RetrainButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isRetraining)
            {
                MessageBox.Show("模型正在重训练中，请稍后再试", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(
                "确定要启动模型重训练吗？\n这将使用误报反馈数据优化模型。",
                "确认重训练",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes) return;

            _isRetraining = true;
            RetrainButton.IsEnabled = false;
            RetrainButton.Content = "训练中...";

            try
            {
                var success = await _apiService!.StartRetrainAsync();

                if (success)
                {
                    MessageBox.Show(
                        "模型重训练已启动！\n训练完成后将自动更新模型权重。",
                        "成功",
                        MessageBoxButton.OK,
                        MessageBoxImage.Information);

                    _ = Task.Run(async () =>
                    {
                        while (true)
                        {
                            await Task.Delay(2000);
                            var isTraining = await _apiService.GetRetrainStatusAsync();
                            if (!isTraining) break;
                        }

                        await Dispatcher.InvokeAsync(() =>
                        {
                            _isRetraining = false;
                            RetrainButton.IsEnabled = true;
                            RetrainButton.Content = "重训练模型";
                            MessageBox.Show("模型重训练已完成！", "完成", MessageBoxButton.OK, MessageBoxImage.Information);
                        });
                    });
                }
                else
                {
                    MessageBox.Show("启动重训练失败", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                    _isRetraining = false;
                    RetrainButton.IsEnabled = true;
                    RetrainButton.Content = "重训练模型";
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"启动重训练失败: {ex.Message}", "错误", MessageBoxButton.OK, MessageBoxImage.Error);
                _isRetraining = false;
                RetrainButton.IsEnabled = true;
                RetrainButton.Content = "重训练模型";
            }
        }

        private void DefectListView_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
        }

        private static System.Windows.Media.Color ColorFromHex(string hex)
        {
            return (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        }

        protected override async void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            
            _cancellationTokenSource?.Cancel();
            _messageQueue?.Dispose();
            _imageCacheService?.ClearCache();
            _apiService?.Dispose();
            
            if (_mqttClient != null)
            {
                await _mqttClient.DisconnectAsync();
            }
            
            _cancellationTokenSource?.Dispose();
        }
    }
}
