using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;

namespace DefectDetectionClient.Models
{
    public class DefectMessage : INotifyPropertyChanged
    {
        private BitmapImage? _imageSource;
        private bool _isImageLoading;
        private bool _isFalsePositive;
        private bool _isReporting;

        public int id { get; set; }
        public string image_path { get; set; } = string.Empty;
        public double confidence { get; set; }
        public string class_name { get; set; } = string.Empty;
        public string timestamp { get; set; } = string.Empty;
        public string device_id { get; set; } = string.Empty;

        public bool is_false_positive
        {
            get => _isFalsePositive;
            set
            {
                _isFalsePositive = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FalsePositiveButtonText));
                OnPropertyChanged(nameof(FalsePositiveButtonEnabled));
            }
        }

        public bool IsReporting
        {
            get => _isReporting;
            set
            {
                _isReporting = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(FalsePositiveButtonText));
                OnPropertyChanged(nameof(FalsePositiveButtonEnabled));
            }
        }

        public string FalsePositiveButtonText => IsReporting ? "提交中..." : is_false_positive ? "取消误报" : "标记误报";
        public bool FalsePositiveButtonEnabled => !IsReporting;

        public BitmapImage? ImageSource
        {
            get => _imageSource;
            set
            {
                _imageSource = value;
                OnPropertyChanged();
            }
        }

        public bool IsImageLoading
        {
            get => _isImageLoading;
            set
            {
                _isImageLoading = value;
                OnPropertyChanged();
            }
        }

        public DateTime ParsedTimestamp
        {
            get
            {
                if (DateTime.TryParse(timestamp, out var result))
                {
                    return result;
                }
                return DateTime.Now;
            }
        }

        public string ConfidenceDisplay => $"{(confidence * 100):F1}%";
        public string TimestampDisplay => ParsedTimestamp.ToString("yyyy-MM-dd HH:mm:ss");

        public event PropertyChangedEventHandler? PropertyChanged;

        protected virtual void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
