using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace DefectDetectionClient.Converters
{
    public class FalsePositiveTextConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isFalsePositive)
            {
                return isFalsePositive ? "误报" : "正常";
            }
            return "正常";
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class FalsePositiveColorConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isFalsePositive)
            {
                return isFalsePositive ? new SolidColorBrush(Color.FromRgb(0x95, 0xA5, 0xA6)) 
                                       : new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C));
            }
            return new SolidColorBrush(Color.FromRgb(0xE7, 0x4C, 0x3C));
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }

    public class FalsePositiveBgConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            if (value is bool isFalsePositive)
            {
                return isFalsePositive ? new SolidColorBrush(Color.FromRgb(0x95, 0xA5, 0xA6)) 
                                       : new SolidColorBrush(Color.FromRgb(0xF3, 0x9C, 0x12));
            }
            return new SolidColorBrush(Color.FromRgb(0xF3, 0x9C, 0x12));
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotImplementedException();
        }
    }
}
