using System;
using UnityEngine;
using UnityEngine.UI;

namespace GalacticScale.MultiStar {
    // Lives on the same Canvas as its parent window. Native UI handles input,
    // scaling, window visibility and draw order (including blocking clicks).
    internal sealed class DysonStrip {
        RectTransform root,owner;
        Text title,detail;
        Font font;
        readonly Image[] choices=new Image[7];
        readonly Vector3[] corners=new Vector3[4];
        readonly Action<int> select;
        int n=-1;
        Canvas canvas;
        static readonly Color dark=new Color32(25,34,41,255),idle=new Color32(49,65,75,255),
            active=new Color32(15,116,132,255),cyan=new Color32(128,235,246,255);
        internal DysonStrip(Action<int> select=null){this.select=select;}
        static RectTransform Box(Transform parent,string name,float x0,float x1,float top,float height){
            var obj=new GameObject(name,typeof(RectTransform));obj.layer=parent.gameObject.layer;
            var t=(RectTransform)obj.transform;t.SetParent(parent,false);
            t.anchorMin=new Vector2(x0,1);t.anchorMax=new Vector2(x1,1);
            t.offsetMin=new Vector2(2,-top-height);t.offsetMax=new Vector2(-2,-top);
            return t;
        }
        Text Label(Transform parent,float y,float h,int size,Color color,TextAnchor align){
            var rect=Box(parent,"Label",0,1,y,h);
            var t=rect.gameObject.AddComponent<Text>();t.font=font;t.fontSize=size;
            t.resizeTextForBestFit=true;t.resizeTextMinSize=10;t.resizeTextMaxSize=size;
            t.alignment=align;t.color=color;t.supportRichText=false;t.raycastTarget=false;
            return t;
        }
        internal void Hide(){if(root!=null&&root.gameObject.activeSelf)root.gameObject.SetActive(false);}
        internal void Show(Component window,string caption,string info,int count=0,int selected=-1){
            var target=window.GetComponent<RectTransform>();
            if(target==null)return;
            if(root==null||owner!=target||n!=count){
                if(root!=null){Hide();UnityEngine.Object.Destroy(root.gameObject);}
                owner=target;n=count;canvas=owner.GetComponentInParent<Canvas>();
                var sample=owner.GetComponentInChildren<Text>(true);
                font=sample!=null?sample.font:null;
                if(font==null)font=Resources.GetBuiltinResource<Font>("Arial.ttf");
                root=Box(owner,"MultiStar Dyson",0,1,0,66);
                var bg=root.gameObject.AddComponent<Image>();bg.color=dark;
                var line=Box(root,"Rule",0,1,0,1).gameObject.AddComponent<Image>();line.color=cyan;
                var inner=Box(root,"Contents",0,1,0,65);inner.offsetMin=new Vector2(10,-65);inner.offsetMax=new Vector2(-10,0);
                title=Label(inner,4,23,15,cyan,TextAnchor.MiddleLeft);
                if(count==0)detail=Label(inner,25,30,15,Color.white,TextAnchor.MiddleLeft);
                else for(int i=0;i<=count;i++){
                    int slot=i-1;
                    float a=i==0?0:(i+.5f)/(count+1.5f),b=(i+1.5f)/(count+1.5f);
                    var cell=Box(inner,"Target "+slot,a,b,30,27);
                    var image=choices[i]=cell.gameObject.AddComponent<Image>();
                    var button=cell.gameObject.AddComponent<Button>();button.targetGraphic=image;
                    var nav=button.navigation;nav.mode=Navigation.Mode.None;button.navigation=nav;
                    button.onClick.AddListener(()=>select(slot));
                    Label(cell,0,27,15,Color.white,TextAnchor.MiddleCenter).text=i==0?"All":((char)('A'+slot)).ToString();
                }
            }
            if(!root.gameObject.activeSelf)root.gameObject.SetActive(true);
            title.text=caption;
            if(count==0)detail.text=info;
            else for(int i=0;i<=n;i++)choices[i].color=i-1==selected?active:idle;
            // Keep the extension on screen when the base window is dragged low.
            owner.GetWorldCorners(corners);
            var cam=canvas==null||canvas.renderMode==RenderMode.ScreenSpaceOverlay?null:canvas.worldCamera;
            Vector2 bottom=RectTransformUtility.WorldToScreenPoint(cam,corners[0]),top=RectTransformUtility.WorldToScreenPoint(cam,corners[2]);
            float w=Mathf.Max(290,owner.rect.width-20),h=count>0?66:60;
            float scale=Mathf.Max(.01f,(top.y-bottom.y)/Mathf.Max(1,owner.rect.height));
            bool below=bottom.y>=(h+3)*scale;
            bool side=!below&&Screen.height-top.y<(h+3)*scale;
            bool left=bottom.x>Screen.width-top.x;
            var anchor=side?new Vector2(left?0:1,1):new Vector2(.5f,below?0:1);
            root.anchorMin=root.anchorMax=anchor;
            root.pivot=side?new Vector2(left?1:0,1):new Vector2(.5f,below?1:0);
            root.sizeDelta=new Vector2(w,h);
            root.anchoredPosition=side?new Vector2(left?-2:2,-36):new Vector2(0,below?-2:2);
        }
    }
}
