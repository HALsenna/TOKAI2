using UnityEngine;
using UnityEngine.UI;

namespace Daidatsugoku
{
    // Native uGUI paths drawn for TOKAI2; no product artwork or external image.
    internal sealed class TelopCardSketch : MaskableGraphic
    {
        private bool rescue;
        public void SetRescue(bool value)
        {
            if (rescue == value) return;
            rescue = value;
            SetVerticesDirty();
        }
        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (rescue)
            {
                var left = new Vector2(.07f,.51f);
                var right = new Vector2(.92f,.52f);
                Curve(mesh,left,new Vector2(.34f,.86f),new Vector2(.66f,.85f),right,3.6f);
                Curve(mesh,left,new Vector2(.34f,.20f),new Vector2(.66f,.18f),right,3.6f);
                Ring(mesh,new Vector2(.50f,.51f),.16f,.22f,3f);
                Ring(mesh,new Vector2(.49f,.50f),.056f,.077f,4.2f);
                Segment(mesh,new Vector2(.25f,.20f),new Vector2(.80f,.86f),9f,new Color(1f,.973f,.923f));
                Segment(mesh,new Vector2(.25f,.20f),new Vector2(.80f,.86f),4.5f,color);
                Segment(mesh,new Vector2(.25f,.77f),new Vector2(.21f,.90f),2f,color);
                Segment(mesh,new Vector2(.37f,.82f),new Vector2(.36f,.96f),2.1f,color);
                Segment(mesh,new Vector2(.70f,.26f),new Vector2(.75f,.17f),2f,color);
            }
            else
            {
                Segment(mesh,new Vector2(.12f,.52f),new Vector2(.86f,.53f),4.6f,color);
                Segment(mesh,new Vector2(.62f,.78f),new Vector2(.86f,.53f),4.6f,color);
                Segment(mesh,new Vector2(.86f,.53f),new Vector2(.63f,.28f),4.6f,color);
                Segment(mesh,new Vector2(.20f,.30f),new Vector2(.48f,.31f),2.5f,color);
                Segment(mesh,new Vector2(.13f,.74f),new Vector2(.34f,.75f),2.5f,color);
            }
        }

        private void Curve(VertexHelper mesh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float width)
        {
            var prev = a;
            for(int i=1;i<=18;i++)
            {
                float t=i/18f, u=1-t;
                var next=u*u*u*a+3*u*u*t*b+3*u*t*t*c+t*t*t*d;
                Segment(mesh,prev,next,width,color);
                prev=next;
            }
        }
        private void Ring(VertexHelper mesh, Vector2 center, float rx, float ry, float w)
        {
            var prev=center+new Vector2(rx,0);
            for(int i=1;i<=30;i++)
            {
                float a=i*2*Mathf.PI/30;
                var next=center+new Vector2(Mathf.Cos(a)*rx,Mathf.Sin(a)*ry);
                Segment(mesh,prev,next,w,color);
                prev=next;
            }
        }
        private void Segment(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color paint)
        {
            var r=rectTransform.rect;
            Vector2 p=new(r.x+a.x*r.width,r.y+a.y*r.height), q=new(r.x+b.x*r.width,r.y+b.y*r.height);
            Vector2 d=q-p, n=new Vector2(-d.y,d.x).normalized*(width*.5f);
            int start=mesh.currentVertCount;
            mesh.AddVert(p+n,paint,Vector2.zero); mesh.AddVert(p-n,paint,Vector2.zero);
            mesh.AddVert(q-n,paint,Vector2.zero); mesh.AddVert(q+n,paint,Vector2.zero);
            mesh.AddTriangle(start,start+1,start+2); mesh.AddTriangle(start,start+2,start+3);
        }
    }
}
