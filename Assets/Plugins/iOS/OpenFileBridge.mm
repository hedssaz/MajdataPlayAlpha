#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import "UnityAppController.h"
#import "UnityInterface.h"
#import "PlayerLoopGuard.h"
#if __has_include("UI/UnityScene.h")
#import "UI/UnityScene.h"
#define MAJ_HAS_UNITY_SCENE 1
#endif

// Copies chart archives opened from other apps into the temporary directory. The game takes them from a queue,
// because the first ones may arrive before any GameObject exists.

static NSMutableArray<NSString*>* s_openedFiles;
static int s_pendingCopies;

static NSMutableArray<NSString*>* OpenedFiles()
{
    static dispatch_once_t once;
    dispatch_once(&once, ^{ s_openedFiles = [NSMutableArray array]; });
    return s_openedFiles;
}

static BOOL IsChartArchive(NSURL* url)
{
    NSString* extension = url.pathExtension.lowercaseString;
    return url.isFileURL && ([extension isEqualToString:@"zip"] || [extension isEqualToString:@"adx"]);
}

static BOOL CopyArchive(NSURL* source, NSString* target, NSError** error)
{
    // Coordination downloads files that are still in the cloud and waits for their owner to finish writing.
    __block BOOL copied = NO;
    __block NSError* copyError = nil;
    NSError* coordinationError = nil;
    [[[NSFileCoordinator alloc] initWithFilePresenter:nil]
        coordinateReadingItemAtURL:source
                           options:0
                             error:&coordinationError
                        byAccessor:^(NSURL* url) {
        copied = [[NSFileManager defaultManager] copyItemAtURL:url toURL:[NSURL fileURLWithPath:target] error:&copyError];
    }];
    *error = coordinationError ?: copyError;
    return copied;
}

static void OpenArchive(NSURL* url)
{
    BOOL isScoped = [url startAccessingSecurityScopedResource];
    @synchronized (OpenedFiles()) { s_pendingCopies++; }
    dispatch_async(dispatch_get_global_queue(QOS_CLASS_USER_INITIATED, 0), ^{
        // A directory of its own keeps the name and lets the same file be opened again.
        NSString* directory = [[NSTemporaryDirectory() stringByAppendingPathComponent:@"maicharts_inbox"]
            stringByAppendingPathComponent:NSUUID.UUID.UUIDString];
        NSString* target = [directory stringByAppendingPathComponent:url.lastPathComponent];
        NSError* error = nil;
        [[NSFileManager defaultManager] createDirectoryAtPath:directory withIntermediateDirectories:YES attributes:nil error:nil];
        BOOL copied = CopyArchive(url, target, &error);
        if (!copied)
            NSLog(@"[OpenFileBridge] copy failed: %@", error);
        // iOS leaves its own copy of a file shared without access to the original in Documents/Inbox.
        else if ([url.URLByDeletingLastPathComponent.lastPathComponent isEqualToString:@"Inbox"] &&
                 [url.path containsString:[NSHomeDirectory() stringByAppendingPathComponent:@"Documents/Inbox"]])
            [[NSFileManager defaultManager] removeItemAtURL:url error:nil];
        if (isScoped)
            [url stopAccessingSecurityScopedResource];

        @synchronized (OpenedFiles())
        {
            [OpenedFiles() addObject:target];
            s_pendingCopies--;
        }
    });
}

// Returns the next copied archive, or null. The caller passes the string to MajFreeOpenedFile. The file is missing if it could not be read.
extern "C" char* MajTakeOpenedFile()
{
    @synchronized (OpenedFiles())
    {
        NSString* path = OpenedFiles().firstObject;
        if (path == nil)
            return NULL;
        [OpenedFiles() removeObjectAtIndex:0];
        return strdup(path.UTF8String);
    }
}

extern "C" void MajFreeOpenedFile(char* path)
{
    free(path);
}

extern "C" bool MajIsCopyingOpenedFiles()
{
    @synchronized (OpenedFiles()) { return s_pendingCopies > 0; }
}

// Exports without scenes receive files here.
@interface OpenFileBridge : PlayerLoopGuard
@end

@implementation OpenFileBridge

- (BOOL)application:(UIApplication*)app
            openURL:(NSURL*)url
            options:(NSDictionary<UIApplicationOpenURLOptionsKey,id>*)options
{
    if (!IsChartArchive(url))
        return [super application:app openURL:url options:options];
    OpenArchive(url);
    return YES;
}

@end

IMPL_APP_CONTROLLER_SUBCLASS(OpenFileBridge)

#if MAJ_HAS_UNITY_SCENE
// Exports with scenes receive files here instead; iOSPostprocessBuild enters this class in Info.plist.
@interface MajdataPlayScene : UnityScene
@end

@implementation MajdataPlayScene

- (void)openArchivesFromContexts:(NSSet<UIOpenURLContext*>*)contexts
{
    NSSortDescriptor* byName = [NSSortDescriptor sortDescriptorWithKey:@"URL.lastPathComponent" ascending:YES];
    for (UIOpenURLContext* context in [contexts sortedArrayUsingDescriptors:@[ byName ]])
    {
        if (IsChartArchive(context.URL))
            OpenArchive(context.URL);
    }
}

- (void)scene:(UIScene*)scene willConnectToSession:(UISceneSession*)session options:(UISceneConnectionOptions*)options
{
    [self openArchivesFromContexts:options.URLContexts];
    [super scene:scene willConnectToSession:session options:options];
}

- (void)scene:(UIScene*)scene openURLContexts:(NSSet<UIOpenURLContext*>*)contexts
{
    [self openArchivesFromContexts:contexts];
    [super scene:scene openURLContexts:contexts];
}

@end
#endif
