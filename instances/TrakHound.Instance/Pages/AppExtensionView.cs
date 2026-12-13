// Copyright (c) 2026 TrakHound Inc., All Rights Reserved.
// TrakHound Inc. licenses this file to you under the Apache License, Version 2.0.

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using TrakHound.Blazor.Routing;

namespace TrakHound.Instance.Pages
{
    /// <summary>
    /// Renders a Page of another App mounted in a host App. It is the "page" RouteView renders in the host's layout (which gets the host's context),
    /// and cascades the included App's context again around the included Page
    /// </summary>
    public class AppExtensionView : ComponentBase
    {
        public const string ExtensionParameter = nameof(Extension);
        public const string PageTypeParameter = nameof(PageType);
        public const string PageParametersParameter = nameof(PageParameters);


        [Parameter]
        public TrakHoundRouteExtension Extension { get; set; }

        [Parameter]
        public Type PageType { get; set; }

        [Parameter]
        public IReadOnlyDictionary<string, object> PageParameters { get; set; }


        /// <summary>
        /// The RouteData that renders the Page through this view
        /// </summary>
        public static Microsoft.AspNetCore.Components.RouteData CreateRouteData(TrakHoundRouteExtension extension, Type pageType, IReadOnlyDictionary<string, object> pageParameters)
        {
            return new Microsoft.AspNetCore.Components.RouteData(typeof(AppExtensionView), new Dictionary<string, object>
            {
                { ExtensionParameter, extension },
                { PageTypeParameter, pageType },
                { PageParametersParameter, pageParameters }
            });
        }


        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Extension == null || PageType == null) return;

            if (Extension.NotAuthorized)
            {
                // In the host's layout (so the nav keeps working), without changing the user's sign in
                builder.OpenElement(0, "div");
                builder.AddAttribute(1, "class", "trakhound-not-authorized");
                builder.AddContent(2, "You do not have access to this page.");
                builder.CloseElement();
                return;
            }

            // The same values (and names) as AppRoutes cascades for an App's own Pages, for the included App
            // Typed as AppRoutes types them : a named Cascading Parameter is only supplied by a CascadingValue whose type it can be assigned from
            var values = new (string Name, Type Type, object Value)[]
            {
                ("AppId", typeof(string), Extension.AppId),
                ("AppName", typeof(string), Extension.AppName),
                ("Package", typeof(TrakHound.Packages.TrakHoundPackage), Extension.Package),
                ("Client", typeof(TrakHound.Clients.ITrakHoundClient), Extension.Client),
                ("Volume", typeof(TrakHound.Volumes.ITrakHoundVolume), Extension.Volume),
                ("Logger", typeof(TrakHound.Logging.ITrakHoundLogger), Extension.Logger),
                ("Session", typeof(TrakHound.Security.ITrakHoundSession), Extension.Session),
                ("BasePath", typeof(string), Extension.BasePath),
                ("BaseLocation", typeof(string), Extension.BaseLocation),
                ("Parameters", typeof(Dictionary<string, object>), Extension.Parameters),
                ("ExtensionRoute", typeof(string), Extension.ExtensionRoute)
            };

            BuildCascade(builder, values, 0);
        }

        private void BuildCascade(RenderTreeBuilder builder, (string Name, Type Type, object Value)[] values, int index)
        {
            if (index < values.Length)
            {
                builder.OpenComponent(0, typeof(CascadingValue<>).MakeGenericType(values[index].Type));
                builder.AddComponentParameter(1, "Name", values[index].Name);
                builder.AddComponentParameter(2, "Value", values[index].Value);
                builder.AddComponentParameter(3, "ChildContent", (RenderFragment)(b => BuildCascade(b, values, index + 1)));
                builder.CloseComponent();
            }
            else
            {
                // Keyed by Page and prefix, so moving between two mounts of the same Page creates it again (as navigating between Apps would)
                builder.OpenComponent(0, PageType);
                builder.SetKey($"{Extension.ExtensionRoute}:{PageType.FullName}");
                if (PageParameters != null)
                {
                    foreach (var parameter in PageParameters) builder.AddComponentParameter(1, parameter.Key, parameter.Value);
                }
                builder.CloseComponent();
            }
        }
    }
}
