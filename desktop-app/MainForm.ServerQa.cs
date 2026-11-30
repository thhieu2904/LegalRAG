using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace HccLongPhu;

internal sealed partial class MainForm
{
    private async Task<string> EvalQaAsync(CoreWebView2 core,string script)
    {
        if(!Uri.TryCreate(core.Source,UriKind.Absolute,out var source)||!NavigationPolicy.SameOrigin(source,Config.ChatOrigin))
            throw new InvalidOperationException("QA origin mismatch.");
        return await core.ExecuteScriptAsync(script);
    }
    private async Task WaitQaAsync(Func<Task<bool>> predicate,int seconds)
    {
        var timer=Stopwatch.StartNew();
        while(timer.Elapsed.TotalSeconds<seconds){if(await predicate())return;await Task.Delay(500);}
        throw new TimeoutException("QA timed out waiting for the actual page/backend.");
    }
    private async Task RunServerCaptureAsync(string directory)
    {
        Directory.CreateDirectory(directory);
        var report=new Dictionary<string,object?>{["app"]=AppName,["dpi"]=DeviceDpi,
            ["sessionId"]=Process.GetCurrentProcess().SessionId,["processId"]=Environment.ProcessId};
        try
        {
            await WaitQaAsync(async()=>panes[0]?.View?.CoreWebView2 is not null &&
                await panes[0]!.View!.CoreWebView2.ExecuteScriptAsync("document.querySelectorAll('a.service-card').length===20")=="true",40);
            report["portalItems"]=20;WindowState=FormWindowState.Maximized;DesktopCapture.SetForegroundWindow(Handle);
            await Task.Delay(1000);DesktopCapture.Save(Path.Combine(directory,"02-server-app-from-shortcut.png"));
            await SelectTabAsync(2);
            await WaitQaAsync(async()=>panes[2]?.View?.CoreWebView2 is not null &&
                Uri.TryCreate(panes[2]!.View!.CoreWebView2.Source,UriKind.Absolute,out var current)&&
                NavigationPolicy.SameOrigin(current,Config.ChatOrigin)&&
                await EvalQaAsync(panes[2]!.View!.CoreWebView2,"Boolean(document.querySelector('textarea'))")=="true",40);
            var core=panes[2]!.View!.CoreWebView2;report["runtime"]=core.Environment.BrowserVersionString;
            await Task.Delay(700);
            var headers=await EvalQaAsync(core,"Array.from(document.querySelectorAll('[class*=\"MainLayout-module__mainLayout___\"] > header')).filter(e=>getComputedStyle(e).display!=='none').length");
            if(headers!="0")throw new InvalidOperationException("Duplicate web header is still visible.");
            report["visibleInternalHeaders"]=0;
            var question=JsonSerializer.Serialize("Đăng ký khai sinh cho người đã có hồ sơ, giấy tờ cá nhân cần những giấy tờ gì?");
            await EvalQaAsync(core,"(()=>{const el=document.querySelector('textarea');el.focus();"+
                "Object.getOwnPropertyDescriptor(HTMLTextAreaElement.prototype,'value').set.call(el,"+question+");"+
                "el.dispatchEvent(new Event('input',{bubbles:true}));el.dispatchEvent(new Event('change',{bubbles:true}));return true})()");
            await WaitQaAsync(async()=>await EvalQaAsync(core,"Boolean(document.querySelector('button[type=submit]')&&!document.querySelector('button[type=submit]').disabled)")=="true",10);
            await EvalQaAsync(core,"document.querySelector('button[type=submit]').click();true");
            report["questionSentThroughFrontend"]=true;
            var answerTimer=Stopwatch.StartNew();var selected=false;
            await WaitQaAsync(async()=>
            {
                var options=await EvalQaAsync(core,"document.querySelectorAll('[class*=\"documentButton\"]').length");
                if(!selected&&int.TryParse(options,out var count)&&count>0)
                {
                    await EvalQaAsync(core,"(()=>{const b=Array.from(document.querySelectorAll('[class*=\"documentButton\"]'));"+
                        "(b.find(e=>e.textContent.toLowerCase().includes('khai sinh'))||b[0]).click();return true})()");selected=true;
                }
                // Older frontend versions retain the clarification card in history.
                // A real source card is the completion signal for the answer.
                return await EvalQaAsync(core,"document.querySelectorAll('[class*=\"sourceCard\"]').length>0")=="true";
            },240);
            report["clarificationSelected"]=selected;report["responseSeconds"]=Math.Round(answerTimer.Elapsed.TotalSeconds,1);
            report["sources"]=int.Parse(await EvalQaAsync(core,"document.querySelectorAll('[class*=\"sourceCard\"]').length"));
            report["answerCharacters"]=int.Parse(await EvalQaAsync(core,"Array.from(document.querySelectorAll('[class*=\"aiMessage\"] [class*=\"__text___\"]')).reduce((n,e)=>n+e.textContent.length,0)"));
            await EvalQaAsync(core,"(()=>{const h=document.querySelector('[class*=\"ChatHistory-module__chatHistory___\"]');if(h)h.scrollTop=0;return true})()");
            DesktopCapture.SetForegroundWindow(Handle);await Task.Delay(900);
            DesktopCapture.Save(Path.Combine(directory,"03-server-chat-question.png"));
            await EvalQaAsync(core,"(()=>{const h=document.querySelector('[class*=\"ChatHistory-module__chatHistory___\"]');"+
                "const a=Array.from(document.querySelectorAll('[class*=\"aiMessage\"]')).pop();"+
                "if(h&&a){h.scrollTop+=a.getBoundingClientRect().top-h.getBoundingClientRect().top-16;}return true})()");
            await Task.Delay(700);
            DesktopCapture.Save(Path.Combine(directory,"03-server-chat-with-answer.png"));report["success"]=true;
        }
        catch(Exception ex){report["success"]=false;report["error"]=ex.Message;try{DesktopCapture.Save(Path.Combine(directory,"qa-failure.png"));}catch{}}
        finally{File.WriteAllText(Path.Combine(directory,"server-ui-qa.json"),JsonSerializer.Serialize(report,new JsonSerializerOptions{WriteIndented=true}));}
    }
}
