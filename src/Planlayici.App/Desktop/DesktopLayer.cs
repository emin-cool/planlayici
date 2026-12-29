namespace Planlayici.App;

/// <summary>Pencerelerin masaüstü ile normal uygulamalar arasındaki yerini yönetir.</summary>
internal interface IDesktopLayer : IDisposable
{
    /// <summary>Kilitli: normal uygulamaların altında, masaüstünün üstünde.</summary>
    void SendToDesktop();

    /// <summary>Düzenleme: odak alabilecek şekilde öne.</summary>
    void BringForward();
}

/// <summary>Masaüstü bulunamadığında kullanılan yedek. Pencere sırasına karışmaz.</summary>
internal sealed class NormalWindowLayer : IDesktopLayer
{
    public void SendToDesktop()
    {
    }

    public void BringForward()
    {
    }

    public void Dispose()
    {
    }
}
