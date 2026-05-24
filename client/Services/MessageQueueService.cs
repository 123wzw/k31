using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace DefectDetectionClient.Services
{
    public class MessageQueueService<T> : IDisposable
    {
        private readonly BlockingCollection<T> _messageQueue;
        private readonly CancellationTokenSource _cancellationTokenSource;
        private readonly Task _processingTask;
        private readonly Func<T, Task> _processMessageFunc;
        private readonly int _maxQueueSize;
        private bool _isDisposed;

        public int QueueCount => _messageQueue.Count;

        public MessageQueueService(Func<T, Task> processMessageFunc, int maxQueueSize = 100)
        {
            _processMessageFunc = processMessageFunc ?? throw new ArgumentNullException(nameof(processMessageFunc));
            _maxQueueSize = maxQueueSize;
            _messageQueue = new BlockingCollection<T>(maxQueueSize);
            _cancellationTokenSource = new CancellationTokenSource();
            _processingTask = Task.Run(() => ProcessMessagesAsync(_cancellationTokenSource.Token));
        }

        public bool Enqueue(T message)
        {
            if (_isDisposed || _messageQueue.IsAddingCompleted)
            {
                return false;
            }

            if (_messageQueue.Count >= _maxQueueSize)
            {
                if (_messageQueue.TryTake(out _))
                {
                    return _messageQueue.TryAdd(message);
                }
                return false;
            }

            return _messageQueue.TryAdd(message);
        }

        private async Task ProcessMessagesAsync(CancellationToken cancellationToken)
        {
            try
            {
                foreach (var message in _messageQueue.GetConsumingEnumerable(cancellationToken))
                {
                    try
                    {
                        await _processMessageFunc(message);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                    }

                    cancellationToken.ThrowIfCancellationRequested();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }

        public void Dispose()
        {
            if (_isDisposed) return;

            _isDisposed = true;
            _messageQueue.CompleteAdding();
            _cancellationTokenSource.Cancel();

            try
            {
                _processingTask.Wait(TimeSpan.FromSeconds(5));
            }
            catch
            {
            }

            _cancellationTokenSource.Dispose();
            _messageQueue.Dispose();
        }
    }
}
