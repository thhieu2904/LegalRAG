using System.Diagnostics;
using System.IO.Compression;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Web.WebView2.Core;

namespace HccLongPhu;

internal sealed partial class MainForm
{
    private readonly List<Dictionary<string,object?>> fullChecks=[];
    private string fullDirectory="";
    private void SuiteResult(string name,string status,object? details=null)
    {
        fullChecks.Add(new(){["name"]=name,["status"]=status,["details"]=details});
        SuiteWrite();
    }
    private void SuiteWrite()=>File.WriteAllText(Path.Combine(fullDirectory,"full-qa-progress.json"),
        JsonSerializer.Serialize(new{app=AppName,processId=Environment.ProcessId,dpi=DeviceDpi,checks=fullChecks},new JsonSerializerOptions{WriteIndented=true}));
    private async Task SuiteStep(string name,Func<Task<object?>> test)
    {
        try{SuiteResult(name,"PASS",await test());}
        catch(Exception ex){SuiteResult(name,"FAIL",ex.Message);try{SuiteShot("failure-"+fullChecks.Count+".png");}catch{}}
    }
    private void SuiteShot(string name)
    {
        DesktopCapture.SetForegroundWindow(Handle);DesktopCapture.Save(Path.Combine(fullDirectory,name));
    }
    private async Task<string> SuiteEval(CoreWebView2 core,string script)
    {
        if(!Uri.TryCreate(core.Source,UriKind.Absolute,out var uri) ||
            !(NavigationPolicy.SameOrigin(uri,Config.ChatOrigin)||NavigationPolicy.SameOrigin(uri,new Uri(Config.PortalUrl))||
              uri.Scheme=="https"&&uri.Host=="dichvucong.gov.vn"))throw new InvalidOperationException("QA origin outside its scope.");
        return await core.ExecuteScriptAsync(script);
    }
    private async Task<CoreWebView2> SuitePane(int index,string ready="document.readyState==='complete'")
    {
        await SelectTabAsync(index);
        await WaitQaAsync(async()=>
        {
            var core=panes[index]?.View?.CoreWebView2;
            if(core is null||core.Source=="about:blank")return false;
            try{return await SuiteEval(core,ready)=="true";}
            catch(InvalidOperationException){return false;}
        },45);
        return panes[index]!.View!.CoreWebView2;
    }
    private async Task SuiteSet(CoreWebView2 core,string selector,string value)
    {
        await SuiteEval(core,"(()=>{const e=document.querySelector("+JsonSerializer.Serialize(selector)+");if(!e)throw Error('Missing input');e.focus();"+
            "Object.getOwnPropertyDescriptor(e.tagName==='TEXTAREA'?HTMLTextAreaElement.prototype:HTMLInputElement.prototype,'value').set.call(e,"+
            JsonSerializer.Serialize(value)+");e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}));return true})()");
        await Task.Delay(150);
    }
    private async Task SuiteClick(CoreWebView2 core,string selector)=>await SuiteEval(core,
        "(()=>{const e=document.querySelector("+JsonSerializer.Serialize(selector)+");if(!e)throw Error('Missing button');e.click();return true})()");
    private async Task SuiteClickText(CoreWebView2 core,string text)=>await SuiteEval(core,
        "(()=>{const b=Array.from(document.querySelectorAll('button')).find(e=>e.textContent.trim()==="+JsonSerializer.Serialize(text)+");if(!b)throw Error('Missing action');b.click();return true})()");
    private async Task SuiteUserClickText(CoreWebView2 core,string text)
    {
        // Dispatch input into the actual WebView: DOM click() has no browser user activation.
        var pointJson=JsonSerializer.Deserialize<string>(await SuiteEval(core,
            "(()=>{const b=Array.from(document.querySelectorAll('button')).find(e=>e.textContent.trim()==="+JsonSerializer.Serialize(text)+
            ");if(!b||b.disabled)throw Error('Missing enabled action');b.scrollIntoView({block:'center'});const r=b.getBoundingClientRect();return JSON.stringify({x:r.x+r.width/2,y:r.y+r.height/2})})()"));
        using var point=JsonDocument.Parse(pointJson!);
        var x=point.RootElement.GetProperty("x").GetDouble();var y=point.RootElement.GetProperty("y").GetDouble();
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type="mousePressed",x,y,button="left",clickCount=1}));
        await core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent",JsonSerializer.Serialize(new{type="mouseReleased",x,y,button="left",clickCount=1}));
    }
    private async Task SuiteEditField(CoreWebView2 core,string marker,string value)
    {
        await SuiteClick(core,".placeholder_"+marker+" button");
        await WaitQaAsync(async()=>await SuiteEval(core,"Boolean(document.querySelector('[role=dialog] textarea'))")=="true",5);
        await SuiteSet(core,"[role=dialog] textarea",value);
        await SuiteEval(core,"(()=>{const d=document.querySelector('[role=dialog]');const b=Array.from(d.querySelectorAll('button')).find(e=>['Xong','Lưu'].includes(e.textContent.trim()));if(!b)throw Error('No Save field');b.click();return true})()");
        await Task.Delay(120);
    }
    private async Task<string> SuiteField(CoreWebView2 core,string marker)=>await SuiteEval(core,
        "document.querySelector('.placeholder_"+marker+"')?.textContent||''");
    private async Task SuiteUpload(CoreWebView2 core,string filename)
    {
        var dom=JsonDocument.Parse(await core.CallDevToolsProtocolMethodAsync("DOM.getDocument","{}"));
        var root=dom.RootElement.GetProperty("root").GetProperty("nodeId").GetInt32();
        var found=JsonDocument.Parse(await core.CallDevToolsProtocolMethodAsync("DOM.querySelector",JsonSerializer.Serialize(new{nodeId=root,selector="input[type=file]"})));
        var id=found.RootElement.GetProperty("nodeId").GetInt32();
        if(id==0)throw new InvalidOperationException("QR file input missing.");
        await core.CallDevToolsProtocolMethodAsync("DOM.setFileInputFiles",JsonSerializer.Serialize(new{nodeId=id,files=new[]{filename}}));
    }
    private async Task RunFullSuiteAsync(string directory)
    {
        fullDirectory=directory;Directory.CreateDirectory(directory);
        var overall=Stopwatch.StartNew();
        CoreWebView2? portal=null,chat=null;
        await SuiteStep("native_window_and_lazy_tabs",async()=>
        {
            portal=await SuitePane(0,"document.querySelectorAll('a.service-card').length===20");
            var initial=panes.Count(p=>p?.View?.CoreWebView2 is not null);
            if(initial!=1)throw new Exception("Tabs were not created lazily.");
            WindowState=FormWindowState.Normal;Size=new Size(900,640);await Task.Delay(700);
            if(tabs.Cast<SoftButton>().Any(b=>b.RenderedTextWidth>b.AvailableTextWidth || b.RenderedTextHeight>b.AvailableTextHeight))throw new Exception("A tab label is clipped.");
            SuiteShot("01-native-minimum.png");WindowState=FormWindowState.Minimized;await Task.Delay(150);
            if(WindowState!=FormWindowState.Minimized)throw new Exception("Minimize failed.");
            WindowState=FormWindowState.Maximized;await Task.Delay(400);SuiteShot("02-native-maximized.png");
            return new{dpi=DeviceDpi,lazyInitialCount=initial,minimum="900x640",maximized=WindowState.ToString()};
        });
        await SuiteStep("portal_search_filter_empty_reset",async()=>
        {
            portal??=await SuitePane(0,"document.querySelectorAll('a.service-card').length===20");
            await SuiteSet(portal,"#search","khai sinh");await Task.Delay(200);
            if(await SuiteEval(portal,"document.querySelectorAll('a.service-card').length")!="2")throw new Exception("Search result mismatch.");
            SuiteShot("03-search.png");await SuiteSet(portal,"#search","");
            await SuiteEval(portal,"Array.from(document.querySelectorAll('#filters button')).find(b=>b.textContent.includes('Chứng thực')).click();true");
            if(await SuiteEval(portal,"document.querySelectorAll('a.service-card').length")!="5")throw new Exception("Filter mismatch.");
            await SuiteSet(portal,"#search","QA_KHONG_CO_THU_TUC_20261008");
            if(await SuiteEval(portal,"document.querySelectorAll('a.service-card').length===0&&!document.querySelector('#empty-state').hidden")!="true")throw new Exception("Empty state missing.");
            await SuiteClick(portal,"#reset-search");await Task.Delay(150);
            if(await SuiteEval(portal,"document.querySelectorAll('a.service-card').length")!="20")throw new Exception("Reset mismatch.");
            return new{catalog=20,search=2,filter=5,empty=true,reset=true};
        });
        await SuiteStep("procedure_routes_into_native_dvc_tab",async()=>
        {
            portal??=await SuitePane(0);var expected=JsonSerializer.Deserialize<string>(await SuiteEval(portal,"document.querySelector('a.service-card').href"))!;
            await SuiteClick(portal,"a.service-card");
            await WaitQaAsync(async()=>selected==1&&panes[1]?.View?.CoreWebView2 is not null&&
                panes[1]!.View!.CoreWebView2.Source==expected&&await SuiteEval(panes[1]!.View!.CoreWebView2,"document.readyState==='complete'")=="true",45);
            await Task.Delay(600);SuiteShot("04-dvc-procedure.png");
            if(popups.Count!=0)throw new Exception("Procedure opened a popup instead of tab 2.");
            return new{sameApp=true,parametersPreserved=true,popupCount=popups.Count};
        });
        await SuiteStep("dvc_home_and_native_back",async()=>
        {
            var core=await SuitePane(1);var procedure=core.Source;
            await panes[1]!.NavigateAsync(Config.PublicServicesUrl);
            await WaitQaAsync(async()=>core.Source==Config.PublicServicesUrl&&await SuiteEval(core,"document.readyState==='complete'")=="true",45);
            if(!core.CanGoBack||!back.Enabled)throw new Exception("Native Back is not available.");
            back.PerformClick();await WaitQaAsync(()=>Task.FromResult(core.Source==procedure),15);
            return new{home=true,back=true};
        });
        await SuiteStep("dossier_official_page",async()=>
        {
            var core=await SuitePane(3,"document.readyState==='complete'&&Boolean(document.querySelector('input'))");
            if(core.Source!=Config.DossierLookupUrl)throw new Exception("Wrong lookup URL.");
            SuiteShot("05-dossier.png");return new{loaded=true,noDataSubmitted=true};
        });
        await SuiteStep("chat_and_portal_drafts_retained",async()=>
        {
            chat=await SuitePane(2,"Boolean(document.querySelector('textarea'))");
            await SuiteSet(chat,"textarea","BAN NHAP QA KHONG GUI");
            portal=await SuitePane(0);await SuiteSet(portal,"#search","khai sinh");
            await SuitePane(3);await SuitePane(2);
            if(await SuiteEval(chat,"document.querySelector('textarea').value==='BAN NHAP QA KHONG GUI'")!="true")throw new Exception("Chat draft lost.");
            await SuitePane(0);if(await SuiteEval(portal,"document.querySelector('#search').value==='khai sinh'")!="true")throw new Exception("Portal state lost.");
            await SuiteSet(portal,"#search","");await SuitePane(2);await SuiteSet(chat,"textarea","");
            return new{chatDraft=true,portalSearch=true,instances=panes.Count(p=>p?.View?.CoreWebView2 is not null)};
        });
        await SuiteStep("chat_actual_reply_and_form_link",async()=>
        {
            chat??=await SuitePane(2,"Boolean(document.querySelector('textarea'))");
            await SuiteSet(chat,"textarea","Đăng ký khai sinh cần những giấy tờ gì?");
            await SuiteClick(chat,"button[type=submit]");var selectedDoc=false;
            await WaitQaAsync(async()=>
            {
                if(!selectedDoc&&int.Parse(await SuiteEval(chat,"document.querySelectorAll('[class*=documentButton]').length"))>0)
                {
                    await SuiteEval(chat,"(()=>{const b=Array.from(document.querySelectorAll('[class*=documentButton]'));const x=b.find(e=>/^01[.]\\s*Đăng ký khai sinh/.test(e.textContent.trim()))||b.find(e=>e.textContent.includes('01. Đăng ký khai sinh'));if(!x)throw Error('Canonical birth document not offered');x.click();return true})()");selectedDoc=true;
                }
                return await SuiteEval(chat,"document.querySelectorAll('[class*=sourceCard]').length>0")=="true";
            },240);
            SuiteShot("06-chat.png");
            await SuiteClickText(chat,"Điền form");
            await WaitQaAsync(async()=>new Uri(chat.Source).AbsolutePath.StartsWith("/forms/")&&
                await SuiteEval(chat,"document.querySelectorAll('[class*=placeholder_] button').length>=37")=="true",45);
            if(await SuiteEval(chat,"Array.from(document.querySelectorAll('[class*=\"MainLayout-module__mainLayout___\"]>header')).filter(e=>getComputedStyle(e).display!=='none').length")!="0")throw new Exception("Desktop header reappeared on form.");
            return new{reply=true,formLink=true,desktopForm=true};
        });
        await SuiteStep("canonical_form_and_qr_upload_protection",async()=>
        {
            chat??=await SuitePane(2);
            // If the selected answer attached another form, use the verified canonical form in this same instance.
            var path="/forms/44f1cad7-59d1-4914-82a7-663fe8ca37e2/"+Uri.EscapeDataString("5171c66d-980e-4af9-a7b6-9cc2c87c97f7_Mẫu_đăng_ký_khai_sinh.docx");
            if(new Uri(chat.Source).AbsolutePath!=path)
            {
                await panes[2]!.NavigateAsync(Config.ChatOrigin.GetLeftPart(UriPartial.Authority)+path+"?desktop=1");
                await WaitQaAsync(async()=>await SuiteEval(chat,"document.querySelectorAll('[class*=placeholder_] button').length>=37")=="true",45);
            }
            if(await SuiteEval(chat,"Boolean(document.querySelector('.placeholder_scan_ho_ten button'))")!="true")throw new Exception("37-marker template not loaded.");
            await SuiteEditField(chat,"scan_ho_ten","DA SUA QA");
            await SuiteUpload(chat,Path.Combine(directory,"synthetic-qr.png"));
            await WaitQaAsync(async()=> (await SuiteField(chat,"scan_cccd")).Contains("000000000001"),35);
            if(!(await SuiteField(chat,"scan_ho_ten")).Contains("DA SUA QA"))throw new Exception("QR overwrote a manual field.");
            if(!(await SuiteField(chat,"scan_ngay_sinh")).Contains("01/01/1990")||!(await SuiteField(chat,"scan_dia_chi")).Contains("DIA CHI DEMO"))throw new Exception("QR did not map requester fields.");
            SuiteShot("07-qr-upload.png");return new{uploadThroughFrontend=true,protectedName=true,mappedRequesterFields=3};
        });
        await SuiteStep("form_draft_retained_and_37_fields_editable",async()=>
        {
            chat??=await SuitePane(2);
            await SuiteEditField(chat,"form_7","TRE QA");await SuitePane(3);await SuitePane(2);
            if(!(await SuiteField(chat,"form_7")).Contains("TRE QA"))throw new Exception("Form draft lost on tab change.");
            var markerJson=JsonSerializer.Deserialize<string>(await SuiteEval(chat,"JSON.stringify(Array.from(document.querySelectorAll('[class*=placeholder_]')).flatMap(e=>Array.from(e.classList).filter(c=>/^placeholder_[a-zA-Z][a-zA-Z0-9_]*$/.test(c))).map(c=>c.slice(12)).filter((v,i,a)=>a.indexOf(v)===i))"));
            var markers=JsonSerializer.Deserialize<string[]>(markerJson!);
            if(markers is null||markers.Length!=37)throw new Exception("Unexpected marker count.");
            foreach(var marker in markers)
            {
                var value=marker switch{"scan_ho_ten"=>"NGUOI DEMO","scan_cccd"=>"000000000001","scan_ngay_sinh"=>"01/01/1990","scan_dia_chi"=>"DIA CHI DEMO","form_38"=>"2",_=>"QA "+marker};
                await SuiteEditField(chat,marker,value);
            }
            SuiteShot("08-form-filled.png");return new{draft=true,editableFields=37};
        });
        await SuiteStep("camera_mic_capabilities",async()=>
        {
            chat??=await SuitePane(2);
            // ExecuteScript cannot await a Promise, so perform async enumeration and read the completed value.
            await SuiteEval(chat,"navigator.mediaDevices.enumerateDevices().then(d=>{window.__hccQaDevices={videoInputs:d.filter(e=>e.kind==='videoinput').length,audioInputs:d.filter(e=>e.kind==='audioinput').length};});true");
            await WaitQaAsync(async()=>await SuiteEval(chat,"Boolean(window.__hccQaDevices)")=="true",8);
            var capabilities=await SuiteEval(chat,"JSON.stringify({...window.__hccQaDevices,secureContext:isSecureContext,cameraApi:typeof navigator.mediaDevices.getUserMedia,speechRecognition:typeof(window.SpeechRecognition||window.webkitSpeechRecognition)})");
            var decoded=JsonSerializer.Deserialize<string>(capabilities)!;
            var details=JsonSerializer.Deserialize<JsonElement>(decoded);
            SuiteResult("camera_capture_and_qr_decode","NOT RUN","Needs user permission and a physical QR in the live camera; upload is tested separately.");
            SuiteResult("vietnamese_speech_into_field","NOT RUN","Needs user microphone permission and spoken Vietnamese; no recognition events were fabricated.");
            return details;
        });
        await SuiteStep("word_cancel_then_native_save_download",async()=>
        {
            chat??=await SuitePane(2);qaDialogSeen=false;qaDialogAction="cancel";
            await SuiteUserClickText(chat,"Tải Word");
            await WaitQaAsync(()=>Task.FromResult(qaDialogSeen&&qaDialogAction is null),45);
            if(qaDownloadPath is not null)throw new Exception("Canceled save produced a file.");
            qaDialogSeen=false;qaDialogAction="save";qaDownloadPath=null;qaDownload=null;
            await SuiteUserClickText(chat,"Tải Word");
            await WaitQaAsync(()=>Task.FromResult(qaDialogSeen&&qaDownloadPath is not null&&qaDownload?.State==CoreWebView2DownloadState.Completed),45);
            using var zip=ZipFile.OpenRead(qaDownloadPath!);var entry=zip.GetEntry("word/document.xml")??throw new Exception("Not a DOCX.");
            using var stream=entry.Open();var xml=XDocument.Load(stream);XNamespace w="http://schemas.openxmlformats.org/wordprocessingml/2006/main";
            var text=string.Concat(xml.Descendants(w+"t").Select(e=>e.Value));
            if(!text.Contains("NGUOI DEMO")||!text.Contains("000000000001")||!text.Contains("DIA CHI DEMO")||text.Contains("{form_")||text.Contains("{scan_"))throw new Exception("Export content mismatch.");
            SuiteShot("09-word-download-complete.png");return new{cancel=true,nativeDialog=true,download=true,docxValid=true,file=Path.GetFileName(qaDownloadPath)};
        });
        await SuiteStep("popup_keeps_opener",async()=>
        {
            chat??=await SuitePane(2);var initial=popups.Count;
            await SuiteEval(chat,"window.__hccQaPopup=window.open('about:blank','hcc-qa-opener');true");
            await WaitQaAsync(()=>Task.FromResult(popups.Count==initial+1),12);
            var popup=popups.OfType<PopupForm>().Last();
            var hasOpener=await popup.Browser.CoreWebView2.ExecuteScriptAsync("Boolean(window.opener)");
            if(hasOpener!="true")throw new Exception("Popup opener lost.");popup.Close();
            return new{popup=true,opener=true};
        });
        await SuiteStep("desktop_mode_survives_form_reload",async()=>
        {
            chat??=await SuitePane(2);chat.Reload();
            await WaitQaAsync(async()=>await SuiteEval(chat,"document.readyState==='complete'&&document.querySelectorAll('[class*=placeholder_] button').length>=37") == "true",30);
            if(await SuiteEval(chat,"Array.from(document.querySelectorAll('[class*=\"MainLayout-module__mainLayout___\"]>header')).filter(e=>getComputedStyle(e).display!=='none').length")!="0")throw new Exception("Duplicate header after reload.");
            return new{desktopMode=true,duplicateHeaders=0,draftAcrossReloadNotPromised=true};
        });
        await SuiteStep("health_unavailable_retry_recovery_and_draft",SuiteHealthRecovery);
        await SuiteStep("frontend_unavailable_native_error_and_retry",SuiteFrontendUnavailable);
        SuiteResult("dvc_login_sso_transaction","NOT RUN","Login/OTP/credentials and real dossier/payment submissions require the user; no authentication was automated.");
        SuiteResult("physical_word_print","NOT RUN","The downloaded DOCX is verified; physical print is outside this automated session.");
        var result=new{app=AppName,processId=Environment.ProcessId,dpi=DeviceDpi,elapsedSeconds=Math.Round(overall.Elapsed.TotalSeconds,1),checks=fullChecks,
            pass=fullChecks.Count(x=>(string)x["status"]! == "PASS"),fail=fullChecks.Count(x=>(string)x["status"]! == "FAIL"),notRun=fullChecks.Count(x=>(string)x["status"]! == "NOT RUN")};
        File.WriteAllText(Path.Combine(directory,"full-qa-complete.json"),JsonSerializer.Serialize(result,new JsonSerializerOptions{WriteIndented=true}));
    }

    private LaunchOptions SuiteIsolatedOptions(string name)=>options with {DataDirectory=Path.Combine(fullDirectory,name),SuiteDirectory=null,ServerCaptureDirectory=null,DebugPort=null};
    private static Button? SuiteFindButton(Control root,string text)
    {
        foreach(Control child in root.Controls)
        {
            if(child is Button button&&button.Text==text&&button.Visible)return button;
            var nested=SuiteFindButton(child,text);if(nested is not null)return nested;
        }
        return null;
    }
    private void SuiteShotForm(MainForm form,string name)
    {
        DesktopCapture.SetForegroundWindow(form.Handle);DesktopCapture.Save(Path.Combine(fullDirectory,name));
    }
    private async Task<object?> SuiteHealthRecovery()
    {
        // An isolated loopback QA health endpoint; the real backend and Docker keep running.
        var listener=new TcpListener(IPAddress.Loopback,0);listener.Start();
        var port=((IPEndPoint)listener.LocalEndpoint).Port;var healthy=false;
        using var stop=new CancellationTokenSource();
        var responder=Task.Run(async()=>
        {
            while(!stop.IsCancellationRequested)
            {
                using var client=await listener.AcceptTcpClientAsync(stop.Token);
                var stream=client.GetStream();var bytes=new byte[2048];if(await stream.ReadAsync(bytes,stop.Token)==0)continue;
                var response=System.Text.Encoding.ASCII.GetBytes("HTTP/1.1 "+(healthy?"200 OK":"503 Service Unavailable")+"\r\nContent-Type: application/json\r\nContent-Length: 2\r\nConnection: close\r\n\r\n{}");
                await stream.WriteAsync(response,stop.Token);
            }
        });
        try
        {
            using var probe=new MainForm(Config with {ChatHealthUrl=$"http://localhost:{port}/health"},SuiteIsolatedOptions("health-probe"));probe.Show(this);
            await WaitQaAsync(()=>Task.FromResult(probe.panes[0]?.View?.CoreWebView2 is not null),30);
            await probe.SelectTabAsync(2);
            await WaitQaAsync(async()=>probe.backendChecked&&probe.panes[2]?.View?.CoreWebView2 is CoreWebView2 c&&c.Source!="about:blank"&&await SuiteEval(c,"Boolean(document.querySelector('textarea'))") == "true",30);
            if(probe.backendAvailable||!probe.backendNotice.Visible)throw new Exception("Missing unavailable-backend warning.");
            var core=probe.panes[2]!.View!.CoreWebView2;
            await SuiteSet(core,"textarea","QA GIU NHAP KHI THU LAI");SuiteShotForm(probe,"10-health-unavailable.png");
            healthy=true;probe.backendChecked=false;probe.backendRetry.PerformClick();
            await WaitQaAsync(()=>Task.FromResult(probe.backendChecked&&probe.backendAvailable&&!probe.backendNotice.Visible),12);
            if(await SuiteEval(core,"document.querySelector('textarea').value==='QA GIU NHAP KHI THU LAI'")!="true")throw new Exception("Retry lost the draft.");
            SuiteShotForm(probe,"11-health-recovered.png");probe.Close();
            return new{simulatedHealth503Then200=true,nativeRetry=true,draftRetained=true,realBackendStopped=false};
        }
        finally
        {
            stop.Cancel();listener.Stop();try{await responder;}catch(OperationCanceledException){}catch(SocketException){}
            DesktopCapture.SetForegroundWindow(Handle);
        }
    }
    private async Task<object?> SuiteFrontendUnavailable()
    {
        var reserve=new TcpListener(IPAddress.Loopback,0);reserve.Start();var port=((IPEndPoint)reserve.LocalEndpoint).Port;reserve.Stop();
        using var probe=new MainForm(Config with {ChatUrl=$"http://localhost:{port}/chat",ChatHealthUrl=$"http://localhost:{port}/health"},SuiteIsolatedOptions("frontend-probe"));probe.Show(this);
        await WaitQaAsync(()=>Task.FromResult(probe.panes[0]?.View?.CoreWebView2 is not null),30);
        await probe.SelectTabAsync(2);
        await WaitQaAsync(()=>Task.FromResult(probe.panes[2]?.Failed==true&&probe.backendChecked),20);
        var retry=SuiteFindButton(probe.panes[2]!,"Thử lại")??throw new Exception("Native frontend Retry is missing.");
        var completions=0;probe.panes[2]!.View!.CoreWebView2.NavigationCompleted+=(_,_)=>completions++;
        retry.PerformClick();await WaitQaAsync(()=>Task.FromResult(completions>0&&probe.panes[2]!.Failed),20);
        SuiteShotForm(probe,"12-frontend-unavailable.png");probe.Close();DesktopCapture.SetForegroundWindow(Handle);
        return new{isolatedUnusedPort=true,nativeError=true,retry=true,noCrash=true,realFrontendStopped=false};
    }
}
