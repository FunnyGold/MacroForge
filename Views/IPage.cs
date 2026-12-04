namespace MacroForge.Views;

/// <summary>页面接口：主窗口在切换页面时调用。</summary>
public interface IPage
{
    void OnEnter();
    void OnLeave();
    void RefreshState();
}
