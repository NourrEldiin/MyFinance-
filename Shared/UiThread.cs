using System.Diagnostics;

namespace MyFinance.Ui;

/// <summary>
/// Thread-safe helpers for updating Windows Forms controls from background threads.
/// Uses InvokeRequired + BeginInvoke/Invoke; CheckForIllegalCrossThreadCalls is never disabled.
/// </summary>
public static class UiThread
{
    /// <summary>Runs the action on the control's UI thread without blocking the caller.</summary>
    public static void Post(Control control, Action action)
    {
        if (control.IsDisposed || control.Disposing) return;

        if (control.InvokeRequired)
        {
            try
            {
                control.BeginInvoke(action);
            }
            catch (ObjectDisposedException ex)
            {
                Debug.WriteLine("UI update skipped, control disposed: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                Debug.WriteLine("UI update skipped, no window handle: " + ex.Message);
            }
        }
        else
        {
            action();
        }
    }

    /// <summary>Runs the action on the UI thread and waits for it (only call from background threads).</summary>
    public static void Send(Control control, Action action)
    {
        if (control.IsDisposed || control.Disposing) return;

        if (control.InvokeRequired)
        {
            try
            {
                control.Invoke(action);
            }
            catch (ObjectDisposedException ex)
            {
                Debug.WriteLine("UI update skipped, control disposed: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                Debug.WriteLine("UI update skipped, no window handle: " + ex.Message);
            }
        }
        else
        {
            action();
        }
    }
}
