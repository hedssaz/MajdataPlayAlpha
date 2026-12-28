#import <Foundation/Foundation.h>
#import <UIKit/UIKit.h>
#import "UnityAppController.h"
#import "UnityInterface.h"
#import "PlayerLoopGuard.h"
#if __has_include("UI/UnityScene.h")
#import "UI/UnityScene.h"
#define MAJ_HAS_UNITY_SCENE 1
#endif

// Takes chart archives opened from other apps. The game reads their paths from a queue, because the first ones may arrive
// before any GameObject exists.
//
// A shared archive that iOS left in Documents/Inbox is the only copy that the player may have. It is moved to
// Documents/ImportQueue, where it stays until its charts are imported (see ChartImporter.QueueDirectoryName). Of a file
// that is opened in its place, a copy in the temporary directory is used.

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

// Moves an archive out of Documents/Inbox. Returns nil for a file from another place.
static NSString* MoveFromInbox(NSURL* url)
{
    NSString* documents = [NSHomeDirectory() stringByAppendingPathComponent:@"Documents"];
    if (![url.path.stringByDeletingLastPathComponent hasSuffix:[documents stringByAppendingPathComponent:@"Inbox"]])
        return nil;
    NSFileManager* files = [NSFileManager defaultManager];
    NSString* directory = [documents stringByAppendingPathComponent:@"ImportQueue"];
    [files createDirectoryAtPath:directory withIntermediateDirectories:YES attributes:nil error:nil];
    NSString* name = url.lastPathComponent;
    NSString* target = [directory stringByAppendingPathComponent:name];
    for (int i = 1; [files fileExistsAtPath:target]; i++)
        target = [directory stringByAppendingPathComponent:
            [NSString stringWithFormat:@"%@ (%d).%@", name.stringByDeletingPathExtension, i, name.pathExtension]];
    NSError* error = nil;
    if ([files moveItemAtPath:url.path toPath:target error:&error])
        return target;
    NSLog(@"[OpenFileBridge] move failed: %@", error);
    return nil;
}

static void OpenArchive(NSURL* url)
{
    if (NSString* path = MoveFromInbox(url))
    {
        @synchronized (OpenedFiles()) { [OpenedFiles() addObject:path]; }
        return;
    }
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
        if (isScoped)
            [url stopAccessingSecurityScopedResource];

        @synchronized (OpenedFiles())
        {
            [OpenedFiles() addObject:target];
            s_pendingCopies--;
        }
    });
}

// Returns the path of the next archive, or null. The caller passes the string to MajFreeOpenedFile. The file is missing if it could not be read.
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
