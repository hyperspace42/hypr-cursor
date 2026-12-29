using System;

namespace Hypr
{
    internal sealed unsafe partial class Renderer
    {
        Tile covered;
        byte[] foregroundPixels;
        float[] shadowRows;

        // Keep the halo on the destination. Only the cursor's own alpha casts a shadow.
        void DrawShadowed(double scale,Motion m,Settings s,double now)
        {
            int bytes=checked(stride*height);
            if(foregroundPixels==null || foregroundPixels.Length<bytes)
            {
                foregroundPixels=new byte[bytes];
                shadowRows=new float[bytes/4];
            }
            else Array.Clear(foregroundPixels,0,bytes);
            byte* target=bits;
            fixed(byte* front=foregroundPixels)
            {
                DrawPointer(scale,m,s,now,front);
                bits=target;
                if(covered.right<=covered.left || covered.bottom<=covered.top)return;
                // A separable Gaussian on the occupied tile, in logical pixels.
                double sigma=Math.Max(.35,1.15*scale);
                int radius=(int)Math.Min(32,Math.Ceiling(2.6*sigma));
                int dx=(int)Math.Round(.75*scale),dy=(int)Math.Round(1.5*scale);
                double* weights=stackalloc double[2*radius+1];
                double sum=0;
                for(int i=-radius;i<=radius;i++)sum+=weights[radius+i]=Math.Exp(-.5*i*i/(sigma*sigma));
                int left=Math.Max(0,covered.left+dx-radius),right=Math.Min(width,covered.right+dx+radius);
                int top=Math.Max(0,covered.top+dy-radius),bottom=Math.Min(height,covered.bottom+dy+radius);
                for(int x=left;x<right;x++)
                {
                    int from=Math.Max(covered.left,x-dx-radius),to=Math.Min(covered.right,x-dx+radius+1);
                    for(int y=covered.top;y<covered.bottom;y++)
                    {
                        byte* row=front+y*stride+3;
                        double alpha=0;
                        for(int i=from;i<to;i++)alpha+=row[i*4]*weights[i-x+dx+radius];
                        shadowRows[y*width+x]=(float)alpha;
                    }
                }
                double opacity=.36/(255*sum*sum);
                for(int y=top;y<bottom;y++)
                {
                    int from=Math.Max(covered.top,y-dy-radius),to=Math.Min(covered.bottom,y-dy+radius+1);
                    for(int x=left;x<right;x++)
                    {
                        int at=y*stride+4*x;
                        double alpha=0;
                        for(int j=from;j<to;j++)alpha+=shadowRows[j*width+x]*weights[j-y+dy+radius];
                        double through=(1-front[at+3]/255.0)*(1-alpha*opacity);
                        for(int i=at;i<at+3;i++)target[i]=(byte)(front[i]+target[i]*through+.5);
                        target[at+3]=(byte)(255-(255-target[at+3])*through+.5);
                    }
                }
            }
        }
    }
}
