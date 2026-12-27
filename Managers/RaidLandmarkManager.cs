using System;
using System.Globalization;
using SDG.Unturned;
using UnityEngine;

namespace RaidableBases.Managers
{
    // Same visible location labels used by the native dashboard map.
    // Query main-thread data only; never advertise hidden editor locations.
    internal static class RaidLandmarkManager
    {
        private static readonly string[] Compass={"N","NE","E","SE","S","SW","W","NW"};

        internal static string Describe(Vector3 raidOrigin)
        {
            if(!Level.isLoaded || !Finite(raidOrigin.x) || !Finite(raidOrigin.z))return null;
            try
            {
                var system=LocationDevkitNodeSystem.Get();
                if(system==null)return null;
                var nodes=system.GetAllNodes();
                if(nodes==null)return null;
                string nearest=null;
                float best=float.PositiveInfinity,dxBest=0f,dzBest=0f;
                foreach(var node in nodes)
                {
                    if(node==null || !node.isVisibleOnMap || string.IsNullOrWhiteSpace(node.locationName))continue;
                    Vector3 point=node.transform.position;
                    float dx=raidOrigin.x-point.x,dz=raidOrigin.z-point.z;
                    float squared=dx*dx+dz*dz;
                    if(!Finite(squared) || squared>best)continue;
                    string name=RaidDiscoveryManager.SafeText(node.locationName.Trim(),40);
                    if(string.IsNullOrWhiteSpace(name) || name=="Unknown")continue;
                    if(squared==best && nearest!=null && string.CompareOrdinal(name,nearest)>=0)continue;
                    nearest=name;best=squared;dxBest=dx;dzBest=dz;
                }
                if(nearest==null)return null;
                if(best<1f)return "Near "+nearest;
                float direction=(Mathf.Atan2(dxBest,dzBest)*Mathf.Rad2Deg+360f)%360f;
                int sector=Mathf.FloorToInt((direction+22.5f)/45f)%8;
                return Mathf.Sqrt(best).ToString("0",CultureInfo.InvariantCulture)+"m "+Compass[sector]+" of "+nearest;
            }
            catch(Exception)
            {
                // Missing/unavailable map labels never prevent raid discovery.
                return null;
            }
        }

        private static bool Finite(float value){return !float.IsNaN(value) && !float.IsInfinity(value);}
    }
}
